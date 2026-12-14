namespace SocialOps.Api.Features.Conversations.Application.Dtos;

public sealed record CreateInternalNoteRequest(string Content);

public sealed record InternalNoteResponse(
    Guid Id,
    Guid ConversationId,
    Guid AuthorUserId,
    string AuthorName,
    string Content,
    DateTime CreatedAt);
