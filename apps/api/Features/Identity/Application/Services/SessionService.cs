using System.Security.Cryptography;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SocialOps.Api.Features.Identity.Domain;
using SocialOps.Api.Features.Security.Application;
using SocialOps.Api.Shared.Auth;
using SocialOps.Api.Shared.Data;

namespace SocialOps.Api.Features.Identity.Application.Services;

public sealed record RefreshToken(string Value, DateTime ExpiresAt);

// Refresh tokens work once. Each use replaces the token, so a stolen copy shows itself: whoever
// comes second, thief or owner, presents a token that was already used and the session ends.
public sealed class SessionService(
    SocialOpsDbContext db,
    IOptions<JwtOptions> options,
    SecurityEventLog securityLog,
    IHttpContextAccessor httpContextAccessor,
    TimeProvider clock)
{
    private const int SessionIdSize = 16;
    private const int SecretSize = 32;

    // Two tabs often refresh at the same moment with the same cookie. That is not theft.
    private static readonly TimeSpan ReuseGrace = TimeSpan.FromSeconds(30);

    private DateTime UtcNow => clock.GetUtcNow().UtcDateTime;

    public (UserSession Session, RefreshToken Token) Create(Guid userId, Guid organizationId)
    {
        var http = httpContextAccessor.HttpContext;
        var userAgent = http?.Request.Headers.UserAgent.ToString();
        var now = UtcNow;
        var id = Guid.NewGuid();
        var token = GenerateToken(id);
        var session = new UserSession
        {
            Id = id,
            UserId = userId,
            OrganizationId = organizationId,
            TokenHash = Hash(token),
            RotatedAt = now,
            CreatedAt = now,
            ExpiresAt = now.AddDays(options.Value.SessionMaxDays),
            IpAddress = http?.Connection.RemoteIpAddress?.ToString(),
            UserAgent = userAgent is { Length: > 300 } ? userAgent[..300] : userAgent
        };
        db.UserSessions.Add(session);

        return (session, new RefreshToken(token, session.ExpiresAt));
    }

    // Null when the session cannot continue. The token is null when another tab just rotated it:
    // the browser already holds the new cookie.
    public async Task<(UserSession Session, RefreshToken? Token)?> RotateAsync(
        string presentedToken,
        CancellationToken cancellationToken)
    {
        var session = await FindAsync(presentedToken, cancellationToken);
        var now = UtcNow;

        if (session is null ||
            session.RevokedAt is not null ||
            session.ExpiresAt <= now ||
            session.RotatedAt.AddHours(options.Value.SessionIdleHours) <= now)
        {
            return null;
        }

        var presentedHash = Hash(presentedToken);

        if (HashesMatch(presentedHash, session.TokenHash))
        {
            var token = GenerateToken(session.Id);
            session.PreviousTokenHash = session.TokenHash;
            session.TokenHash = Hash(token);
            session.RotatedAt = now;

            try
            {
                await db.SaveChangesAsync(cancellationToken);

                return (session, new RefreshToken(token, session.ExpiresAt));
            }
            catch (DbUpdateConcurrencyException)
            {
                await db.Entry(session).ReloadAsync(cancellationToken);

                if (session.RevokedAt is not null)
                {
                    return null;
                }
            }
        }

        if (HashesMatch(presentedHash, session.PreviousTokenHash) && now - session.RotatedAt <= ReuseGrace)
        {
            return (session, null);
        }

        Revoke(session, "token_reused");
        await db.SaveChangesAsync(CancellationToken.None);
        await securityLog.RecordAsync(
            SecurityEventTypes.RefreshTokenReused,
            session.OrganizationId,
            session.UserId,
            "A used refresh token was presented again, so the session was ended. It may have been stolen.");

        return null;
    }

    // Only the current token may end a session, so an old copy cannot be used to sign people out.
    public async Task<UserSession?> EndAsync(string presentedToken, CancellationToken cancellationToken)
    {
        var session = await FindAsync(presentedToken, cancellationToken);

        if (session is null ||
            session.RevokedAt is not null ||
            !HashesMatch(Hash(presentedToken), session.TokenHash))
        {
            return null;
        }

        Revoke(session, "logout");
        await db.SaveChangesAsync(cancellationToken);

        return session;
    }

    public async Task<IReadOnlyList<UserSession>> GetActiveAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = UtcNow;
        var idleCutoff = now.AddHours(-options.Value.SessionIdleHours);

        return await db.UserSessions
            .Where(x => x.UserId == userId &&
                        x.RevokedAt == null &&
                        x.ExpiresAt > now &&
                        x.RotatedAt > idleCutoff)
            .OrderByDescending(x => x.RotatedAt)
            .ToListAsync(cancellationToken);
    }

    // The caller saves, so ending sessions commits together with the change that required it.
    public async Task<int> RevokeOthersAsync(Guid userId, Guid keepSessionId, string reason, CancellationToken cancellationToken)
    {
        var others = await db.UserSessions
            .Where(x => x.UserId == userId && x.RevokedAt == null && x.Id != keepSessionId)
            .ToListAsync(cancellationToken);

        foreach (var session in others)
        {
            Revoke(session, reason);
        }

        return others.Count;
    }

    public void Revoke(UserSession session, string reason)
    {
        session.RevokedAt = UtcNow;
        session.RevokedReason = reason;
    }

    private async Task<UserSession?> FindAsync(string token, CancellationToken cancellationToken)
    {
        byte[] bytes;

        try
        {
            bytes = WebEncoders.Base64UrlDecode(token);
        }
        catch (FormatException)
        {
            return null;
        }

        if (bytes.Length != SessionIdSize + SecretSize)
        {
            return null;
        }

        var id = new Guid(bytes.AsSpan(0, SessionIdSize));

        return await db.UserSessions.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    private static string GenerateToken(Guid sessionId) =>
        WebEncoders.Base64UrlEncode([.. sessionId.ToByteArray(), .. RandomNumberGenerator.GetBytes(SecretSize)]);

    // The secret is 256 random bits, so a plain SHA-256 is enough; slow hashes are for passwords.
    private static string Hash(string token) =>
        Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));

    private static bool HashesMatch(string left, string? right) =>
        right is not null &&
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(left), Convert.FromHexString(right));
}
