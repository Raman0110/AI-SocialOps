using SocialOps.Api.Features.Identity.Domain;
using SocialOps.Api.Features.Organizations.Domain;

namespace SocialOps.Api.Features.Conversations.Domain;

public sealed class ConversationAuditEvent
{
    public Guid Id { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid ConversationId { get; set; }
    public Guid ActorUserId { get; set; }
    public required string EventType { get; set; }
    public required string Summary { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Organization Organization { get; set; } = null!;
    public Conversation Conversation { get; set; } = null!;
    public User Actor { get; set; } = null!;
}
