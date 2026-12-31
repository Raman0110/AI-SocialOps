using SocialOps.Api.Features.Conversations.Application.Abstractions;
using SocialOps.Api.Features.Conversations.Application.Dtos;
using SocialOps.Api.Features.Conversations.Domain;
using SocialOps.Api.Shared.Exceptions;

namespace SocialOps.Api.Features.Conversations.Application.Services;

public sealed class MessageService
{
    private readonly IConversationRepository _conversationRepository;
    private readonly IMessageRepository _messageRepository;
    private readonly MessageDeliveryService _delivery;

    public MessageService(
        IConversationRepository conversationRepository,
        IMessageRepository messageRepository,
        MessageDeliveryService delivery)
    {
        _conversationRepository = conversationRepository;
        _messageRepository = messageRepository;
        _delivery = delivery;
    }

    public async Task<MessageResponse> AddAsync(
        Guid conversationId,
        AddMessageRequest request,
        CancellationToken cancellationToken = default)
    {
        var conversation = await _conversationRepository.GetByIdAsync(
                conversationId,
                cancellationToken);

        if (conversation is null)
        {
            throw new ResourceNotFoundException("Conversation does not exist.");
        }

        var externalMessageId = request.ExternalMessageId?.Trim();

        if (!string.IsNullOrWhiteSpace(externalMessageId))
        {
            var exists = await _messageRepository.ExistsByExternalMessageIdAsync(
                    externalMessageId,
                    cancellationToken);

            if (exists)
            {
                throw new ConflictException("Message already exists.");
            }
        }

        var sentAt = DateTime.UtcNow;

        var message = new Message
        {
            Id = Guid.NewGuid(),
            ConversationId = conversationId,
            Direction = request.Direction,
            SenderType = request.SenderType,
            Content = request.Content.Trim(),
            ExternalMessageId = externalMessageId,
            SentAt = sentAt
        };

        if (message.Direction == MessageDirection.Outbound)
        {
            _delivery.BeginAttempt(message);
        }

        await _messageRepository.AddAsync(
            message,
            cancellationToken);

        var trackedConversation = await _conversationRepository.GetTrackedAsync(conversationId, cancellationToken)
            ?? throw new ResourceNotFoundException("Conversation does not exist.");
        trackedConversation.LastMessageAt = sentAt;

        await _messageRepository.SaveChangesAsync(cancellationToken);

        if (message.DeliveryStatus == MessageDeliveryStatus.Pending)
        {
            await _delivery.SendAsync(conversation, message);
        }

        return ToResponse(message);
    }

    public async Task<MessageResponse> RetryDeliveryAsync(
        Guid conversationId,
        Guid messageId,
        CancellationToken cancellationToken = default)
    {
        var conversation = await _conversationRepository.GetByIdAsync(conversationId, cancellationToken)
            ?? throw new ResourceNotFoundException("Conversation does not exist.");

        var message = await _messageRepository.GetTrackedAsync(conversationId, messageId, cancellationToken)
            ?? throw new ResourceNotFoundException("Message does not exist.");

        if (message.Direction != MessageDirection.Outbound ||
            message.DeliveryStatus != MessageDeliveryStatus.Failed)
        {
            throw new BusinessRuleException("Only failed outbound messages can be retried.");
        }

        if (!await _delivery.TryClaimAsync(message, cancellationToken))
        {
            throw new ConflictException("This message is already being sent.");
        }

        await _delivery.SendAsync(conversation, message);

        return ToResponse(message);
    }

    private static MessageResponse ToResponse(Message message)
    {
        return new MessageResponse(
            message.Id,
            message.ConversationId,
            message.Direction,
            message.SenderType,
            message.Content,
            message.ExternalMessageId,
            message.SentAt,
            message.DeliveryStatus,
            message.DeliveryError,
            message.NextDeliveryAttemptAt);
    }
}
