using Microsoft.EntityFrameworkCore;
using SocialOps.Api.Features.Identity.Application.Dtos;
using SocialOps.Api.Features.Identity.Domain;
using SocialOps.Api.Features.Organizations.Domain;
using SocialOps.Api.Features.Security.Application;
using SocialOps.Api.Shared.Data;
using SocialOps.Api.Shared.Exceptions;

namespace SocialOps.Api.Features.Identity.Application.Services;

public enum LoginOutcome
{
    Invalid,
    CodeRequired,
    CodeInvalid,
    Success
}

public sealed record LoginResult(LoginOutcome Outcome, AuthSessionResponse? Response = null, RefreshToken? RefreshToken = null)
{
    public static readonly LoginResult Invalid = new(LoginOutcome.Invalid);
    public static readonly LoginResult CodeRequired = new(LoginOutcome.CodeRequired);
    public static readonly LoginResult CodeInvalid = new(LoginOutcome.CodeInvalid);

    public static LoginResult Success(AuthSessionResponse response, RefreshToken? refreshToken) =>
        new(LoginOutcome.Success, response, refreshToken);
}

public sealed class AuthService
{
    private readonly SocialOpsDbContext _dbContext;
    private readonly CredentialService _credentials;
    private readonly SessionService _sessions;
    private readonly SecurityEventLog _securityLog;
    private readonly JwtTokenService _tokenService;

    public AuthService(
        SocialOpsDbContext dbContext,
        CredentialService credentials,
        SessionService sessions,
        SecurityEventLog securityLog,
        JwtTokenService tokenService)
    {
        _dbContext = dbContext;
        _credentials = credentials;
        _sessions = sessions;
        _securityLog = securityLog;
        _tokenService = tokenService;
    }

    public async Task<LoginResult> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        var normalizedEmail = NormalizeEmail(request.Email);
        var user = await GetUserAsync(normalizedEmail, cancellationToken);

        if (user is null || !user.IsActive)
        {
            _credentials.VerifyNobody(request.Password);

            return LoginResult.Invalid;
        }

        var membership = request.OrganizationId.HasValue
            ? user.Memberships.SingleOrDefault(x => x.OrganizationId == request.OrganizationId.Value)
            : user.Memberships.OrderBy(x => x.CreatedAt).FirstOrDefault();
        var organizationId = membership?.OrganizationId;

        if (!await _credentials.TryBeginAttemptAsync(user, cancellationToken))
        {
            // Same answer and same work as a wrong password: a lockout must not confirm the account.
            _credentials.VerifyNobody(request.Password);

            return LoginResult.Invalid;
        }

        if (!_credentials.VerifyPassword(user, request.Password) || membership is null)
        {
            await _credentials.RecordFailureAsync(user, organizationId, "Wrong password.");

            return LoginResult.Invalid;
        }

        var usedRecoveryCode = false;

        if (user.MfaEnabledAt is not null)
        {
            if (!string.IsNullOrWhiteSpace(request.RecoveryCode))
            {
                usedRecoveryCode = _credentials.UseRecoveryCode(user, request.RecoveryCode);
            }
            else if (string.IsNullOrWhiteSpace(request.Code))
            {
                await _credentials.RefundAttemptAsync(user, cancellationToken);

                return LoginResult.CodeRequired;
            }

            if (!usedRecoveryCode && !_credentials.VerifyTotp(user, request.Code ?? string.Empty))
            {
                await _credentials.RecordFailureAsync(user, organizationId, "Correct password, wrong second factor.");

                return LoginResult.CodeInvalid;
            }
        }

        var (session, refreshToken) = _sessions.Create(user.Id, membership.OrganizationId);

        if (!await _credentials.TryCompleteAttemptAsync(user, cancellationToken))
        {
            return LoginResult.Invalid;
        }

        if (usedRecoveryCode)
        {
            await _securityLog.RecordAsync(
                SecurityEventTypes.RecoveryCodeUsed,
                organizationId,
                user.Id,
                $"Used a recovery code; {user.RecoveryCodeHashes.Count} left.");
        }

        await _securityLog.RecordAsync(
            SecurityEventTypes.LoginSucceeded,
            organizationId,
            user.Id,
            user.MfaEnabledAt is null ? "Signed in with a password." : "Signed in with a password and second factor.");

        return LoginResult.Success(
            _tokenService.Create(user, membership, session.Id, MapMemberships(user)),
            refreshToken);
    }

    // A tab names the workspace it is showing. Without that, switching workspace in one tab would
    // silently move the others, and their next change would land in the wrong workspace.
    public async Task<LoginResult> RefreshAsync(
        string refreshToken,
        Guid? organizationId,
        CancellationToken cancellationToken)
    {
        if (await _sessions.RotateAsync(refreshToken, cancellationToken) is not { } rotated)
        {
            return LoginResult.Invalid;
        }

        var user = await GetUserByIdAsync(rotated.Session.UserId, cancellationToken);
        var targetOrganizationId = organizationId ?? rotated.Session.OrganizationId;
        var membership = user?.Memberships.SingleOrDefault(x => x.OrganizationId == targetOrganizationId);

        return user is null || membership is null || !user.IsActive
            ? LoginResult.Invalid
            : LoginResult.Success(
                _tokenService.Create(user, membership, rotated.Session.Id, MapMemberships(user)),
                rotated.Token);
    }

    public async Task LogoutAsync(string refreshToken, CancellationToken cancellationToken)
    {
        if (await _sessions.EndAsync(refreshToken, cancellationToken) is { } session)
        {
            await _securityLog.RecordAsync(
                SecurityEventTypes.LoggedOut, session.OrganizationId, session.UserId, "Signed out.");
        }
    }

    public async Task<CurrentSessionResponse?> GetCurrentAsync(
        Guid userId,
        Guid organizationId,
        CancellationToken cancellationToken)
    {
        var user = await GetUserByIdAsync(userId, cancellationToken);
        var membership = user?.Memberships.SingleOrDefault(x => x.OrganizationId == organizationId);

        return user is null || membership is null || !user.IsActive
            ? null
            : new CurrentSessionResponse(
                new AuthUserResponse(user.Id, user.Name, user.Email),
                MapMembership(membership),
                MapMemberships(user));
    }

    public async Task<AuthSessionResponse?> SwitchOrganizationAsync(
        Guid userId,
        Guid sessionId,
        Guid organizationId,
        CancellationToken cancellationToken)
    {
        var user = await GetUserByIdAsync(userId, cancellationToken);
        var membership = user?.Memberships.SingleOrDefault(x => x.OrganizationId == organizationId);

        if (user is null || membership is null || !user.IsActive)
        {
            return null;
        }

        await MoveSessionAsync(sessionId, organizationId, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return _tokenService.Create(user, membership, sessionId, MapMemberships(user));
    }

    // So the next refresh stays in the workspace the user moved to.
    private async Task MoveSessionAsync(Guid sessionId, Guid organizationId, CancellationToken cancellationToken)
    {
        var session = await _dbContext.UserSessions.SingleAsync(x => x.Id == sessionId, cancellationToken);
        session.OrganizationId = organizationId;
    }

    public async Task<AuthSessionResponse?> CreateOrganizationAsync(
        Guid userId,
        Guid sessionId,
        string organizationName,
        CancellationToken cancellationToken)
    {
        var user = await GetUserByIdAsync(userId, cancellationToken);

        if (user is null || !user.IsActive)
        {
            return null;
        }

        var name = organizationName.Trim();
        var nameExists = await _dbContext.Organizations
            .AnyAsync(x => x.Name.ToLower() == name.ToLower(), cancellationToken);

        if (nameExists)
        {
            throw new ConflictException("An organization with this name already exists.");
        }

        var now = DateTime.UtcNow;
        var organization = new Organization
        {
            Id = Guid.NewGuid(),
            Name = name,
            CreatedAt = now
        };
        var membership = new OrganizationMembership
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            User = user,
            OrganizationId = organization.Id,
            Organization = organization,
            Role = MembershipRole.Owner,
            CreatedAt = now
        };

        _dbContext.Organizations.Add(organization);
        _dbContext.OrganizationMemberships.Add(membership);
        await MoveSessionAsync(sessionId, organization.Id, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);

        return _tokenService.Create(user, membership, sessionId, MapMemberships(user));
    }

    public static string NormalizeEmail(string email) => email.Trim().ToUpperInvariant();

    private Task<User?> GetUserAsync(string normalizedEmail, CancellationToken cancellationToken) =>
        _dbContext.Users
            .Include(x => x.Memberships)
            .ThenInclude(x => x.Organization)
            .SingleOrDefaultAsync(x => x.NormalizedEmail == normalizedEmail, cancellationToken);

    private Task<User?> GetUserByIdAsync(Guid id, CancellationToken cancellationToken) =>
        _dbContext.Users
            .Include(x => x.Memberships)
            .ThenInclude(x => x.Organization)
            .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    private static IReadOnlyList<AuthOrganizationResponse> MapMemberships(User user) =>
        user.Memberships
            .OrderBy(x => x.Organization.Name)
            .Select(MapMembership)
            .ToArray();

    private static AuthOrganizationResponse MapMembership(OrganizationMembership membership) =>
        new(membership.OrganizationId, membership.Organization.Name, membership.Role.ToString());
}
