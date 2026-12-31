using SocialOps.Api.Features.Conversations.Domain;
using SocialOps.Api.Features.SocialAccounts.Domain;

namespace SocialOps.Api.Features.Conversations.Application.Dtos;

public sealed record CreateConversationResponse(
    Guid Id,
    Guid OrganizationId,
    Guid CustomerId,
    Guid SocialIdentityId,
    Guid SocialAccountId,
    ConversationStatus Status,
    string? ExternalConversationId,
    DateTime CreatedAt
);

public sealed record UpdateConversationStatusRequest(ConversationStatus Status);
public sealed record UpdateConversationPriorityRequest(ConversationPriority Priority);
public sealed record UpdateConversationTagsRequest(IReadOnlyList<string> Tags);
public sealed record BulkUpdateConversationStatusRequest(IReadOnlyList<Guid> ConversationIds, ConversationStatus Status);
public sealed record BulkUpdateConversationPriorityRequest(IReadOnlyList<Guid> ConversationIds, ConversationPriority Priority);
public sealed record BulkUpdateConversationTagsRequest(IReadOnlyList<Guid> ConversationIds, string Tag, string Operation);
public sealed record BulkConversationUpdateResponse(int UpdatedCount);

public sealed record ConversationStatusResponse(Guid ConversationId, ConversationStatus Status);

public sealed record GetConversationResponse(
    Guid Id,
    Guid OrganizationId,
    string CustomerName,
    SocialPlatform Platform,
    string Username,
    string SocialAccountName,
    ConversationStatus Status,
    IReadOnlyList<GetConversationMessageResponse> Messages,
    Guid? AssignedToUserId,
    string? AssignedToName,
    ConversationPriority Priority,
    IReadOnlyList<string> Tags
);

public sealed record GetConversationMessageResponse(
    Guid Id,
    MessageDirection Direction,
    MessageSenderType SenderType,
    string Content,
    DateTime SentAt,
    MessageDeliveryStatus DeliveryStatus,
    string? DeliveryError,
    DateTime? NextDeliveryAttemptAt
);
