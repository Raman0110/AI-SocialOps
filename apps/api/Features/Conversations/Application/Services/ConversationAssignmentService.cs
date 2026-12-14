using Microsoft.EntityFrameworkCore;
using SocialOps.Api.Features.Conversations.Application.Dtos;
using SocialOps.Api.Features.Conversations.Domain;
using SocialOps.Api.Features.Identity.Domain;
using SocialOps.Api.Shared.Data;
using SocialOps.Api.Shared.Exceptions;

namespace SocialOps.Api.Features.Conversations.Application.Services;

public sealed class ConversationAssignmentService
{
    private readonly SocialOpsDbContext _dbContext;

    public ConversationAssignmentService(SocialOpsDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<AssignableMemberResponse>> GetAssignableMembersAsync(
        Guid organizationId,
        CancellationToken cancellationToken) =>
        await AssignableMemberships(organizationId)
            .OrderBy(x => x.User.Name)
            .Select(x => new AssignableMemberResponse(x.UserId, x.User.Name, x.Role.ToString()))
            .ToListAsync(cancellationToken);

    public async Task<ConversationAssignmentResponse> AssignAsync(
        Guid organizationId,
        Guid conversationId,
        Guid userId,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        // One message for every ineligible case, so it does not reveal users of other workspaces.
        var assigneeName = await AssignableMemberships(organizationId)
            .Where(x => x.UserId == userId)
            .Select(x => x.User.Name)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new BusinessRuleException(
                "The assignee must be an active member of this workspace who can handle conversations.");

        await SetAssigneeAsync(organizationId, conversationId, userId, actorUserId, assigneeName, cancellationToken);

        return new ConversationAssignmentResponse(conversationId, userId, assigneeName);
    }

    public async Task<ConversationAssignmentResponse> UnassignAsync(
        Guid organizationId,
        Guid conversationId,
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        await SetAssigneeAsync(organizationId, conversationId, null, actorUserId, null, cancellationToken);

        return new ConversationAssignmentResponse(conversationId, null, null);
    }

    private IQueryable<OrganizationMembership> AssignableMemberships(Guid organizationId) =>
        _dbContext.OrganizationMemberships
            .AsNoTracking()
            .Where(x => x.OrganizationId == organizationId &&
                        x.Role != MembershipRole.Viewer &&
                        x.User.IsActive);

    private async Task SetAssigneeAsync(
        Guid organizationId,
        Guid conversationId,
        Guid? userId,
        Guid actorUserId,
        string? assigneeName,
        CancellationToken cancellationToken)
    {
        var conversation = await _dbContext.Conversations
            .SingleOrDefaultAsync(
                x => x.Id == conversationId && x.OrganizationId == organizationId,
                cancellationToken)
            ?? throw new ResourceNotFoundException("Conversation was not found.");

        conversation.AssignedToUserId = userId;
        _dbContext.ConversationAuditEvents.Add(new ConversationAuditEvent
        {
            Id = Guid.NewGuid(),
            OrganizationId = organizationId,
            ConversationId = conversationId,
            ActorUserId = actorUserId,
            EventType = "assignment_changed",
            Summary = userId.HasValue ? $"Assigned conversation to {assigneeName}." : "Removed conversation assignment.",
            CreatedAt = DateTime.UtcNow
        });
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
