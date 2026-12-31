namespace SocialOps.Api.Features.Security.Domain;

// An append-only log entry chained to the one before it. It has no foreign keys on purpose:
// evidence must outlive the users and workspaces it is about.
public sealed class SecurityEvent
{
    public long Sequence { get; set; }

    public DateTime OccurredAt { get; set; }

    public required string EventType { get; set; }

    public Guid? OrganizationId { get; set; }

    public Guid? UserId { get; set; }

    public string? IpAddress { get; set; }

    public required string Summary { get; set; }

    public required string PreviousHash { get; set; }

    public required string Hash { get; set; }
}
