using Microsoft.EntityFrameworkCore;
using SocialOps.Api.Features.Conversations.Application.Dtos;
using SocialOps.Api.Features.Conversations.Domain;
using SocialOps.Api.Features.Identity.Domain;
using SocialOps.Api.Features.Tickets.Application.Dtos;
using SocialOps.Api.Features.Tickets.Domain;
using SocialOps.Api.Shared.Data;
using SocialOps.Api.Shared.Exceptions;

namespace SocialOps.Api.Features.Tickets.Application.Services;

public sealed class TicketService(SocialOpsDbContext db)
{
    private const int MaxPageSize = 100;

    public async Task<TicketPageResponse> GetAsync(
        Guid organizationId,
        TicketStatus? status,
        AssigneeFilter? assignee,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        if (status.HasValue && !Enum.IsDefined(status.Value))
            throw new BusinessRuleException("The requested ticket status is invalid.");

        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var query = db.SupportTickets.AsNoTracking().Where(x => x.OrganizationId == organizationId);

        if (status.HasValue) query = query.Where(x => x.Status == status.Value);

        if (assignee is not null)
        {
            var assigneeId = assignee.UserId;
            query = query.Where(x => x.AssignedToUserId == assigneeId);
        }

        var total = await query.CountAsync(ct);
        var items = await Project(query
                .OrderByDescending(x => x.CreatedAt)
                .ThenBy(x => x.Id)
                .Skip((int)Math.Min((long)(page - 1) * pageSize, int.MaxValue))
                .Take(pageSize))
            .ToListAsync(ct);

        // The join does not promise to keep the order of the page it was given.
        return new TicketPageResponse(
            items.OrderByDescending(x => x.CreatedAt).ThenBy(x => x.Id).ToList(), total, page, pageSize);
    }

    public async Task<TicketResponse> UpdateStatusAsync(
        Guid organizationId,
        Guid ticketId,
        Guid actorUserId,
        TicketStatus status,
        CancellationToken ct)
    {
        if (!Enum.IsDefined(status)) throw new BusinessRuleException("The requested ticket status is invalid.");

        var ticket = await FindAsync(organizationId, ticketId, ct);

        if (ticket.Status != status)
        {
            AddAudit(ticket, actorUserId, "ticket_status_changed",
                $"Changed ticket '{ticket.Title}' from {ticket.Status} to {status}.");
            ticket.Status = status;
            await db.SaveChangesAsync(ct);
        }

        return await GetOneAsync(ticket.Id, ct);
    }

    public async Task<TicketResponse> AssignAsync(
        Guid organizationId,
        Guid ticketId,
        Guid actorUserId,
        Guid? userId,
        CancellationToken ct)
    {
        string? assigneeName = null;

        if (userId.HasValue)
        {
            assigneeName = await db.OrganizationMemberships
                .Where(x => x.OrganizationId == organizationId &&
                            x.UserId == userId.Value &&
                            x.Role != MembershipRole.Viewer &&
                            x.User.IsActive)
                .Select(x => x.User.Name)
                .SingleOrDefaultAsync(ct)
                ?? throw new BusinessRuleException(
                    "The assignee must be an active member of this workspace who can handle conversations.");
        }

        var ticket = await FindAsync(organizationId, ticketId, ct);

        if (ticket.AssignedToUserId != userId)
        {
            ticket.AssignedToUserId = userId;
            AddAudit(ticket, actorUserId, "ticket_assignment_changed",
                userId.HasValue
                    ? $"Assigned ticket '{ticket.Title}' to {assigneeName}."
                    : $"Removed the assignment of ticket '{ticket.Title}'.");
            await db.SaveChangesAsync(ct);
        }

        return await GetOneAsync(ticket.Id, ct);
    }

    private async Task<SupportTicket> FindAsync(Guid organizationId, Guid ticketId, CancellationToken ct) =>
        await db.SupportTickets.SingleOrDefaultAsync(x => x.Id == ticketId && x.OrganizationId == organizationId, ct)
            ?? throw new ResourceNotFoundException("Ticket was not found.");

    private async Task<TicketResponse> GetOneAsync(Guid ticketId, CancellationToken ct) =>
        await Project(db.SupportTickets.AsNoTracking().Where(x => x.Id == ticketId)).SingleAsync(ct);

    private IQueryable<TicketResponse> Project(IQueryable<SupportTicket> tickets) =>
        from ticket in tickets
        join conversation in db.Conversations on ticket.ConversationId equals conversation.Id
        select new TicketResponse(
            ticket.Id,
            ticket.ConversationId,
            conversation.Customer.Name,
            ticket.Title,
            ticket.Description,
            ticket.Priority,
            ticket.Status,
            ticket.AssignedToUserId,
            ticket.AssignedToUser != null ? ticket.AssignedToUser.Name : null,
            ticket.CreatedAt);

    private void AddAudit(SupportTicket ticket, Guid actorUserId, string eventType, string summary) =>
        db.ConversationAuditEvents.Add(new ConversationAuditEvent
        {
            Id = Guid.NewGuid(),
            OrganizationId = ticket.OrganizationId,
            ConversationId = ticket.ConversationId,
            ActorUserId = actorUserId,
            EventType = eventType,
            Summary = summary,
            CreatedAt = DateTime.UtcNow
        });
}
