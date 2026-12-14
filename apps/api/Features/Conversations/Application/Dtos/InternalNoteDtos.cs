namespace SocialOps.Api.Features.Conversations.Application.Dtos;

public sealed record CreateInternalNoteRequest(string Content);

public sealed record InternalNoteResponse(
    Guid Id,
    Guid ConversationId,
    Guid AuthorUserId,
    string AuthorName,
    string Content,
    DateTime CreatedAt);

public sealed record ConversationAuditResponse(Guid Id, string EventType, string Summary, Guid ActorUserId, string ActorName, DateTime CreatedAt);
