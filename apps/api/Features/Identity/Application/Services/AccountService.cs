using Microsoft.EntityFrameworkCore;
using SocialOps.Api.Features.Identity.Application.Dtos;
using SocialOps.Api.Features.Identity.Domain;
using SocialOps.Api.Features.Security.Application;
using SocialOps.Api.Shared.Data;
using SocialOps.Api.Shared.Exceptions;

namespace SocialOps.Api.Features.Identity.Application.Services;

public sealed record AccountActor(Guid UserId, Guid SessionId, Guid OrganizationId);

// What signed-in people can do to their own account. Changes that weaken or replace a credential
// ask for the password again, so a borrowed or hijacked session is not enough.
public sealed class AccountService(
    SocialOpsDbContext db,
    CredentialService credentials,
    SessionService sessions,
    SecurityEventLog securityLog,
    TimeProvider clock)
{
    private const int MinPasswordLength = 12;
    private const int MaxPasswordLength = 128;

    public async Task<AccountSecurityResponse> GetAsync(AccountActor actor, CancellationToken cancellationToken)
    {
        var user = await GetUserAsync(actor, cancellationToken);
        var active = await sessions.GetActiveAsync(actor.UserId, cancellationToken);

        return new AccountSecurityResponse(
            user.MfaEnabledAt is not null,
            user.RecoveryCodeHashes.Count,
            active.Select(x => new AccountSessionResponse(
                x.Id, x.Id == actor.SessionId, x.CreatedAt, x.RotatedAt, x.IpAddress, x.UserAgent)).ToArray());
    }

    public async Task ChangePasswordAsync(
        AccountActor actor,
        ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        if (request.NewPassword is not { Length: >= MinPasswordLength and <= MaxPasswordLength })
        {
            throw new BusinessRuleException(
                $"The new password must have between {MinPasswordLength} and {MaxPasswordLength} characters.");
        }

        if (request.NewPassword == request.CurrentPassword)
        {
            throw new BusinessRuleException("The new password must be different from the current one.");
        }

        var user = await GetUserAsync(actor, cancellationToken);
        await ConfirmAsync(actor, user, () => credentials.VerifyPassword(user, request.CurrentPassword), cancellationToken);
        credentials.SetPassword(user, request.NewPassword);
        await sessions.RevokeOthersAsync(user.Id, actor.SessionId, "password_changed", cancellationToken);
        await CompleteAsync(user, cancellationToken);
        await RecordAsync(actor, SecurityEventTypes.PasswordChanged, "Changed the password; other sessions were ended.");
    }

    public async Task<MfaSetupResponse> BeginMfaSetupAsync(
        AccountActor actor,
        string password,
        CancellationToken cancellationToken)
    {
        var user = await GetUserAsync(actor, cancellationToken);

        if (user.MfaEnabledAt is not null)
        {
            throw new ConflictException("Two-step verification is already on.");
        }

        await ConfirmAsync(actor, user, () => credentials.VerifyPassword(user, password), cancellationToken);
        var secret = credentials.BeginTotpSetup(user);
        await CompleteAsync(user, cancellationToken);

        return new MfaSetupResponse(
            secret,
            $"otpauth://totp/SocialOps:{Uri.EscapeDataString(user.Email)}?secret={secret}&issuer=SocialOps");
    }

    // Asking for a code first proves the app was set up correctly, so nobody locks themselves out.
    public async Task<RecoveryCodesResponse> EnableMfaAsync(
        AccountActor actor,
        string code,
        CancellationToken cancellationToken)
    {
        var user = await GetUserAsync(actor, cancellationToken);

        if (user.MfaEnabledAt is not null || user.TotpSecret is null)
        {
            throw new ConflictException("Start setting up two-step verification first.");
        }

        await ConfirmAsync(actor, user, () => credentials.VerifyTotp(user, code), cancellationToken);
        user.MfaEnabledAt = clock.GetUtcNow().UtcDateTime;
        var recoveryCodes = credentials.GenerateRecoveryCodes(user);
        await sessions.RevokeOthersAsync(user.Id, actor.SessionId, "mfa_enabled", cancellationToken);
        await CompleteAsync(user, cancellationToken);
        await RecordAsync(actor, SecurityEventTypes.MfaEnabled, "Turned on two-step verification; other sessions were ended.");

        return new RecoveryCodesResponse(recoveryCodes);
    }

    public async Task DisableMfaAsync(
        AccountActor actor,
        DisableMfaRequest request,
        CancellationToken cancellationToken)
    {
        var user = await GetUserAsync(actor, cancellationToken);

        if (user.MfaEnabledAt is null)
        {
            throw new ConflictException("Two-step verification is not on.");
        }

        await ConfirmAsync(
            actor,
            user,
            () => credentials.VerifyPassword(user, request.Password) &&
                  (credentials.VerifyTotp(user, request.Code) || credentials.UseRecoveryCode(user, request.Code)),
            cancellationToken);
        user.MfaEnabledAt = null;
        user.TotpSecret = null;
        user.RecoveryCodeHashes = [];
        await CompleteAsync(user, cancellationToken);
        await RecordAsync(actor, SecurityEventTypes.MfaDisabled, "Turned off two-step verification.");
    }

    public async Task RevokeSessionAsync(AccountActor actor, Guid sessionId, CancellationToken cancellationToken)
    {
        var session = await db.UserSessions.SingleOrDefaultAsync(
                x => x.Id == sessionId && x.UserId == actor.UserId && x.RevokedAt == null, cancellationToken)
            ?? throw new ResourceNotFoundException("Session was not found.");

        sessions.Revoke(session, "revoked_by_user");
        await db.SaveChangesAsync(cancellationToken);
        await RecordAsync(actor, SecurityEventTypes.SessionRevoked, "Ended one of their sessions.");
    }

    private Task<User> GetUserAsync(AccountActor actor, CancellationToken cancellationToken) =>
        db.Users.SingleAsync(x => x.Id == actor.UserId, cancellationToken);

    private async Task ConfirmAsync(AccountActor actor, User user, Func<bool> check, CancellationToken cancellationToken)
    {
        if (!await credentials.TryBeginAttemptAsync(user, cancellationToken))
        {
            throw new BusinessRuleException("Too many attempts. Try again in 15 minutes.");
        }

        if (!check())
        {
            await credentials.RecordFailureAsync(user, actor.OrganizationId, "Failed to confirm an account change.");

            throw new BusinessRuleException("The password or code is incorrect.");
        }
    }

    private async Task CompleteAsync(User user, CancellationToken cancellationToken)
    {
        if (!await credentials.TryCompleteAttemptAsync(user, cancellationToken))
        {
            throw new ConflictException("Your account changed at the same time. Try again.");
        }
    }

    private Task RecordAsync(AccountActor actor, string eventType, string summary) =>
        securityLog.RecordAsync(eventType, actor.OrganizationId, actor.UserId, summary);
}
