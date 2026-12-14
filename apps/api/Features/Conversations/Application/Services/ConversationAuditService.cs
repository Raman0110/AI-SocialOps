using Microsoft.EntityFrameworkCore;
using SocialOps.Api.Features.Conversations.Application.Dtos;
using SocialOps.Api.Shared.Data;
using SocialOps.Api.Shared.Exceptions;

namespace SocialOps.Api.Features.Conversations.Application.Services;

public sealed class ConversationAuditService(SocialOpsDbContext db)
{
    public async Task<IReadOnlyList<ConversationAuditResponse>> GetAsync(Guid organizationId, Guid conversationId, CancellationToken ct)
    {
        if (!await db.Conversations.AnyAsync(x => x.Id == conversationId && x.OrganizationId == organizationId, ct))
            throw new ResourceNotFoundException("Conversation was not found.");
        return await db.ConversationAuditEvents.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId && x.ConversationId == conversationId)
            .OrderByDescending(x => x.CreatedAt).Take(100)
            .Select(x => new ConversationAuditResponse(x.Id, x.EventType, x.Summary, x.ActorUserId, x.Actor.Name, x.CreatedAt))
            .ToListAsync(ct);
    }
}
