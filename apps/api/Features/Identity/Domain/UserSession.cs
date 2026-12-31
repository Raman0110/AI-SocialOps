namespace SocialOps.Api.Features.Identity.Domain;

// One signed-in browser. Access tokens name their session, so revoking it takes effect on the
// next request instead of when the token expires.
public sealed class UserSession
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    // The workspace the session is currently in; refreshing stays there.
    public Guid OrganizationId { get; set; }

    // SHA-256 of the refresh token. The token itself is never stored.
    public required string TokenHash { get; set; }

    public string? PreviousTokenHash { get; set; }

    public DateTime RotatedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime? RevokedAt { get; set; }

    public string? RevokedReason { get; set; }

    public string? IpAddress { get; set; }

    public string? UserAgent { get; set; }

    public User User { get; set; } = null!;
}
