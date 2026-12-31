using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SocialOps.Api.Features.Security.Domain;
using SocialOps.Api.Shared.Auth;
using SocialOps.Api.Shared.Data;

namespace SocialOps.Api.Features.Security.Application;

public static class SecurityEventTypes
{
    public const string LoginSucceeded = "login_succeeded";
    public const string LoginFailed = "login_failed";
    public const string AccountLocked = "account_locked";
    public const string LoggedOut = "logged_out";
    public const string RefreshTokenReused = "refresh_token_reused";
    public const string SessionRevoked = "session_revoked";
    public const string PasswordChanged = "password_changed";
    public const string MfaEnabled = "mfa_enabled";
    public const string MfaDisabled = "mfa_disabled";
    public const string RecoveryCodeUsed = "recovery_code_used";
    public const string AiReplyFlagged = "ai_reply_flagged";
    public const string AiActionApproved = "ai_action_approved";
    public const string AiActionRejected = "ai_action_rejected";
}

public sealed record SecurityLogVerification(bool Valid, long EventsChecked, long? FirstInvalidSequence);

// Tamper-evident log: each entry's HMAC covers its content and the previous entry's HMAC, so
// editing, removing or reordering entries breaks the chain. The key is not in the database, so
// database access alone is not enough to rebuild it. Removing the newest entries cannot be seen
// from the chain itself; every hash is also written to the application log for that reason.
public sealed class SecurityEventLog(
    IServiceScopeFactory scopeFactory,
    IHttpContextAccessor httpContextAccessor,
    SecurityKeys keys,
    TimeProvider clock,
    ILogger<SecurityEventLog> logger)
{
    private const int MaxAppendAttempts = 10;
    private static readonly string GenesisHash = new('0', 64);

    public async Task RecordAsync(string eventType, Guid? organizationId, Guid? userId, string summary)
    {
        var ipAddress = httpContextAccessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

        for (var attempt = 1; attempt <= MaxAppendAttempts; attempt++)
        {
            // A separate context: the event must be kept even if the caller's work is rolled back.
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<SocialOpsDbContext>();
            var last = await db.SecurityEvents.AsNoTracking()
                .OrderByDescending(x => x.Sequence)
                .Select(x => new { x.Sequence, x.Hash })
                .FirstOrDefaultAsync();

            var entry = new SecurityEvent
            {
                Sequence = (last?.Sequence ?? 0) + 1,
                // Whole milliseconds, so the value read back is the value that was hashed.
                OccurredAt = DateTimeOffset.FromUnixTimeMilliseconds(clock.GetUtcNow().ToUnixTimeMilliseconds()).UtcDateTime,
                EventType = eventType,
                OrganizationId = organizationId,
                UserId = userId,
                IpAddress = ipAddress,
                Summary = summary.Length <= 500 ? summary : summary[..500],
                PreviousHash = last?.Hash ?? GenesisHash,
                Hash = string.Empty
            };
            entry.Hash = ComputeHash(entry);
            db.SecurityEvents.Add(entry);

            try
            {
                await db.SaveChangesAsync();
                logger.LogInformation(
                    "Security event {Sequence} {EventType} user {UserId} organization {OrganizationId} hash {Hash}",
                    entry.Sequence, eventType, userId, organizationId, entry.Hash);

                return;
            }
            catch (Exception exception) when (exception is DbUpdateException or ArgumentException)
            {
                // Another request took this sequence number (the in-memory test database reports
                // that as an ArgumentException).
                await Task.Delay(Random.Shared.Next(5, 25) * attempt);
            }
        }

        logger.LogCritical(
            "Security event {EventType} for user {UserId} could not be stored: {Summary}", eventType, userId, summary);
    }

    public async Task<SecurityLogVerification> VerifyAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SocialOpsDbContext>();
        var previousHash = GenesisHash;
        long expected = 0;

        await foreach (var entry in db.SecurityEvents.AsNoTracking()
                           .OrderBy(x => x.Sequence)
                           .AsAsyncEnumerable()
                           .WithCancellation(cancellationToken))
        {
            expected++;

            if (entry.Sequence != expected ||
                entry.PreviousHash != previousHash ||
                entry.Hash != ComputeHash(entry))
            {
                return new SecurityLogVerification(false, expected, expected);
            }

            previousHash = entry.Hash;
        }

        return new SecurityLogVerification(true, expected, null);
    }

    private string ComputeHash(SecurityEvent entry)
    {
        // A JSON array keeps field boundaries unambiguous, unlike joining strings.
        var content = JsonSerializer.SerializeToUtf8Bytes(new object?[]
        {
            entry.Sequence,
            new DateTimeOffset(entry.OccurredAt).ToUnixTimeMilliseconds(),
            entry.EventType,
            entry.OrganizationId,
            entry.UserId,
            entry.IpAddress,
            entry.Summary,
            entry.PreviousHash
        });

        return Convert.ToHexStringLower(HMACSHA256.HashData(keys.AuditChain, content));
    }
}
