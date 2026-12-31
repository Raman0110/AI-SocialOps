using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SocialOps.Api.Features.Identity.Domain;
using SocialOps.Api.Features.Security.Application;
using SocialOps.Api.Shared.Auth;
using SocialOps.Api.Shared.Data;

namespace SocialOps.Api.Features.Identity.Application.Services;

// Every check of a password or one-time code goes through here, so all of them share one limit.
public sealed class CredentialService(
    SocialOpsDbContext db,
    IPasswordHasher<User> passwordHasher,
    MfaSecretProtector mfaSecrets,
    SecurityEventLog securityLog,
    TimeProvider clock)
{
    public const int MaxAttempts = 5;
    public static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    private static readonly User NobodyUser = new()
    {
        Name = string.Empty, Email = string.Empty, NormalizedEmail = string.Empty, PasswordHash = string.Empty
    };

    private static string? _nobodyHash;

    private DateTime UtcNow => clock.GetUtcNow().UtcDateTime;

    // Spends as long as a real check, so response times do not reveal which emails have accounts.
    public void VerifyNobody(string password) =>
        passwordHasher.VerifyHashedPassword(
            NobodyUser,
            // Made by the configured hasher, so that it costs the same as a real one.
            _nobodyHash ??= passwordHasher.HashPassword(NobodyUser, Guid.NewGuid().ToString()),
            password);

    // Counts the attempt before looking at the credential. Counting afterwards would let a burst
    // of parallel guesses all start before any of them had been counted.
    public async Task<bool> TryBeginAttemptAsync(User user, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            var now = UtcNow;

            if (user.LockoutEndsAt > now)
            {
                return false;
            }

            if (user.LockoutEndsAt is not null)
            {
                user.FailedLoginCount = 0;
                user.LockoutEndsAt = null;
            }

            user.FailedLoginCount += 1;

            // The last allowed attempt locks the account up front; succeeding clears it.
            if (user.FailedLoginCount >= MaxAttempts)
            {
                user.LockoutEndsAt = now + LockoutDuration;
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);

                return true;
            }
            catch (DbUpdateConcurrencyException)
            {
                await db.Entry(user).ReloadAsync(cancellationToken);
            }
        }

        return false;
    }

    // The password was right and only the code is missing, so asking for it is not a failure.
    public async Task RefundAttemptAsync(User user, CancellationToken cancellationToken)
    {
        user.FailedLoginCount -= 1;
        user.LockoutEndsAt = null;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A parallel attempt changed the count; keep the stricter value.
        }
    }

    public async Task RecordFailureAsync(User user, Guid? organizationId, string summary)
    {
        await securityLog.RecordAsync(SecurityEventTypes.LoginFailed, organizationId, user.Id, summary);

        if (user.LockoutEndsAt is not null)
        {
            await securityLog.RecordAsync(
                SecurityEventTypes.AccountLocked,
                organizationId,
                user.Id,
                $"Locked for {LockoutDuration.TotalMinutes:0} minutes after {MaxAttempts} attempts.");
        }
    }

    // Saves the caller's other changes too. False when a parallel attempt got there first, which
    // also stops one code from being accepted twice at the same moment.
    public async Task<bool> TryCompleteAttemptAsync(User user, CancellationToken cancellationToken)
    {
        user.FailedLoginCount = 0;
        user.LockoutEndsAt = null;

        try
        {
            await db.SaveChangesAsync(cancellationToken);

            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    public bool VerifyPassword(User user, string password)
    {
        var result = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password);

        if (result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = passwordHasher.HashPassword(user, password);
        }

        return result != PasswordVerificationResult.Failed;
    }

    public void SetPassword(User user, string password) =>
        user.PasswordHash = passwordHasher.HashPassword(user, password);

    // Marks the code as used on the tracked user; TryCompleteAttemptAsync makes that permanent.
    public bool VerifyTotp(User user, string code)
    {
        if (user.TotpSecret is null)
        {
            return false;
        }

        var step = Totp.FindStep(
            mfaSecrets.Unprotect(user.Id, user.TotpSecret),
            code.Trim(),
            clock.GetUtcNow(),
            user.LastTotpStep);

        if (step is null)
        {
            return false;
        }

        user.LastTotpStep = step.Value;

        return true;
    }

    public bool UseRecoveryCode(User user, string code)
    {
        var hash = HashRecoveryCode(code);

        if (!user.RecoveryCodeHashes.Contains(hash))
        {
            return false;
        }

        user.RecoveryCodeHashes = user.RecoveryCodeHashes.Where(x => x != hash).ToList();

        return true;
    }

    public string BeginTotpSetup(User user)
    {
        var secret = Totp.GenerateSecret();
        user.TotpSecret = mfaSecrets.Protect(user.Id, secret);
        user.LastTotpStep = 0;

        return Totp.ToBase32(secret);
    }

    public IReadOnlyList<string> GenerateRecoveryCodes(User user)
    {
        // 80 random bits each: a fast hash is safe because they cannot be guessed offline.
        var codes = Enumerable.Range(0, 10)
            .Select(_ => string.Join('-', Totp.ToBase32(RandomNumberGenerator.GetBytes(10)).Chunk(4).Select(x => new string(x))))
            .ToArray();
        user.RecoveryCodeHashes = codes.Select(HashRecoveryCode).ToList();

        return codes;
    }

    private static string HashRecoveryCode(string code)
    {
        var normalized = code.Replace("-", string.Empty).Replace(" ", string.Empty).ToUpperInvariant();

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)));
    }
}
