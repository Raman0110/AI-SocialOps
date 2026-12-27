using SocialOps.Api.Features.Tickets.Domain;

namespace SocialOps.Api.Features.Tickets.Application.Dtos;

public sealed record TicketResponse(
    Guid Id,
    Guid ConversationId,
    string CustomerName,
    string Title,
    string Description,
    TicketPriority Priority,
    TicketStatus Status,
    Guid? AssignedToUserId,
    string? AssignedToName,
    DateTime CreatedAt);

public sealed record TicketPageResponse(IReadOnlyList<TicketResponse> Items, int Total, int Page, int PageSize);

public sealed record UpdateTicketStatusRequest(TicketStatus Status);

/// <summary>A null user id removes the assignment.</summary>
public sealed record AssignTicketRequest(Guid? UserId);
