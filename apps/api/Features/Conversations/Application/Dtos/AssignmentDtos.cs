namespace SocialOps.Api.Features.Conversations.Application.Dtos;

public sealed record BulkAssignConversationsRequest(IReadOnlyList<Guid> ConversationIds, Guid? UserId);

public sealed record AssignConversationRequest(Guid UserId);

public sealed record ConversationAssignmentResponse(
    Guid ConversationId,
    Guid? AssignedToUserId,
    string? AssignedToName
);

public sealed record AssignableMemberResponse(
    Guid UserId,
    string Name,
    string Role
);
