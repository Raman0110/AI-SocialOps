using Microsoft.EntityFrameworkCore;
using SocialOps.Api.Features.Conversations.Application.Dtos;
using SocialOps.Api.Features.Conversations.Domain;
using SocialOps.Api.Shared.Data;
using SocialOps.Api.Shared.Exceptions;

namespace SocialOps.Api.Features.Conversations.Application.Services;

public sealed class ConversationStatusService(SocialOpsDbContext db)
{
    public async Task<ConversationStatusResponse> UpdateAsync(Guid organizationId, Guid conversationId, Guid actorUserId, ConversationStatus status, CancellationToken ct)
    {
        if (!Enum.IsDefined(status)) throw new BusinessRuleException("The requested conversation status is invalid.");
        var conversation = await db.Conversations.SingleOrDefaultAsync(x => x.Id == conversationId && x.OrganizationId == organizationId, ct)
            ?? throw new ResourceNotFoundException("Conversation was not found.");
        var previous = conversation.Status;
        if (previous == status) return new ConversationStatusResponse(conversationId, status);

        conversation.Status = status;
        db.ConversationAuditEvents.Add(new ConversationAuditEvent
        {
            Id = Guid.NewGuid(), OrganizationId = organizationId, ConversationId = conversationId,
            ActorUserId = actorUserId, EventType = "status_changed",
            Summary = $"Changed status from {previous} to {status}.", CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);
        return new ConversationStatusResponse(conversationId, status);
    }

    public async Task<ConversationPriority> UpdatePriorityAsync(Guid organizationId, Guid conversationId, Guid actorUserId, ConversationPriority priority, CancellationToken ct)
    {
        if (!Enum.IsDefined(priority)) throw new BusinessRuleException("The requested conversation priority is invalid.");
        var conversation = await db.Conversations.SingleOrDefaultAsync(x => x.Id == conversationId && x.OrganizationId == organizationId, ct)
            ?? throw new ResourceNotFoundException("Conversation was not found.");
        var previous = conversation.Priority;
        if (previous == priority) return priority;
        conversation.Priority = priority;
        db.ConversationAuditEvents.Add(new ConversationAuditEvent
        {
            Id = Guid.NewGuid(), OrganizationId = organizationId, ConversationId = conversationId,
            ActorUserId = actorUserId, EventType = "priority_changed",
            Summary = $"Changed priority from {previous} to {priority}.", CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);
        return priority;
    }

    public async Task<IReadOnlyList<string>> UpdateTagsAsync(Guid organizationId, Guid conversationId, Guid actorUserId, IReadOnlyList<string> tags, CancellationToken ct)
    {
        var normalized = (tags ?? []).Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (normalized.Count > 10 || normalized.Any(x => x.Length > 30))
            throw new BusinessRuleException("A conversation can have up to 10 tags, each no longer than 30 characters.");
        var conversation = await db.Conversations.SingleOrDefaultAsync(x => x.Id == conversationId && x.OrganizationId == organizationId, ct)
            ?? throw new ResourceNotFoundException("Conversation was not found.");
        if (conversation.Tags.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).SequenceEqual(normalized.OrderBy(x => x, StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase))
            return conversation.Tags;
        conversation.Tags = normalized;
        db.ConversationAuditEvents.Add(new ConversationAuditEvent
        {
            Id = Guid.NewGuid(), OrganizationId = organizationId, ConversationId = conversationId,
            ActorUserId = actorUserId, EventType = "tags_changed",
            Summary = normalized.Count == 0 ? "Removed all conversation tags." : $"Updated conversation tags: {string.Join(", ", normalized)}.",
            CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);
        return conversation.Tags;
    }
}
