namespace SocialOps.Api.Features.Conversations.Domain;

public class Message
{
    public Guid Id { get; set; }

    public Guid ConversationId { get; set; }

    public MessageDirection Direction { get; set; }

    public MessageSenderType SenderType { get; set; }

    public required string Content { get; set; }

    public string? ExternalMessageId { get; set; }

    public DateTime SentAt { get; set; } = DateTime.UtcNow;

    public MessageDeliveryStatus DeliveryStatus { get; set; } = MessageDeliveryStatus.None;

    public string? DeliveryError { get; set; }

    // Counts every send, manual or automatic, and never goes down: it is also the concurrency
    // token that stops two workers or two clicks from sending the same reply twice.
    public int DeliveryAttempts { get; set; }

    public DateTime? LastDeliveryAttemptAt { get; set; }

    // Set only while a Pending message is waiting for an automatic retry.
    public DateTime? NextDeliveryAttemptAt { get; set; }

    public Conversation Conversation { get; set; } = null!;

    public MessageAnalysis? Analysis { get; set; }
}