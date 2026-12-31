namespace SocialOps.Api.Features.Identity.Domain;

public sealed class User
{
    public Guid Id { get; set; }

    public required string Name { get; set; }

    public required string Email { get; set; }

    public required string NormalizedEmail { get; set; }

    public required string PasswordHash { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Attempts since the last successful sign-in. Also the concurrency token, so parallel
    // guesses cannot slip past the limit.
    public int FailedLoginCount { get; set; }

    public DateTime? LockoutEndsAt { get; set; }

    // Encrypted, see MfaSecretProtector. Present but not enabled while setup is unfinished.
    public string? TotpSecret { get; set; }

    public DateTime? MfaEnabledAt { get; set; }

    public long LastTotpStep { get; set; }

    public List<string> RecoveryCodeHashes { get; set; } = [];

    public ICollection<OrganizationMembership> Memberships { get; set; } = [];
}
