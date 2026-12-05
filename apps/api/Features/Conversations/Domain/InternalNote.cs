using SocialOps.Api.Features.Identity.Domain;

namespace SocialOps.Api.Features.Conversations.Domain;

public sealed class InternalNote
{
    public Guid Id { get; set; }
    public Guid ConversationId { get; set; }
    public Guid AuthorUserId { get; set; }
    public required string Content { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public Conversation Conversation { get; set; } = null!;
    public User Author { get; set; } = null!;
}
