using Microsoft.EntityFrameworkCore;
using SocialOps.Api.Features.Conversations.Application.Dtos;
using SocialOps.Api.Features.Conversations.Domain;
using SocialOps.Api.Shared.Data;
using SocialOps.Api.Shared.Exceptions;

namespace SocialOps.Api.Features.Conversations.Application.Services;

public sealed class ConversationStatusService(SocialOpsDbContext db)
{
    public async Task<BulkConversationUpdateResponse> BulkUpdateTagsAsync(Guid organizationId, IReadOnlyList<Guid> ids, Guid actorUserId, string tag, string operation, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(tag)) throw new BusinessRuleException("A tag must be between 1 and 30 characters.");
        tag = tag.Trim();
        if (tag.Length is 0 or > 30) throw new BusinessRuleException("A tag must be between 1 and 30 characters.");
        if (operation is not ("Add" or "Remove")) throw new BusinessRuleException("The tag operation must be Add or Remove.");
        var distinctIds = ids.Distinct().ToArray();
        if (distinctIds.Length is 0 or > 100) throw new BusinessRuleException("Select between 1 and 100 conversations.");
        var conversations = await db.Conversations.Where(x => x.OrganizationId == organizationId && distinctIds.Contains(x.Id)).ToListAsync(ct);
        if (conversations.Count != distinctIds.Length) throw new ResourceNotFoundException("One or more conversations were not found.");
        foreach (var conversation in conversations)
        {
            var changed = operation == "Add"
                ? AddTag(conversation.Tags, tag)
                : RemoveTag(conversation.Tags, tag);
            if (!changed) continue;
            if (conversation.Tags.Count > 10) throw new BusinessRuleException("A conversation can have up to 10 tags.");
            db.ConversationAuditEvents.Add(new ConversationAuditEvent
            {
                Id = Guid.NewGuid(), OrganizationId = organizationId, ConversationId = conversation.Id,
                ActorUserId = actorUserId, EventType = "tags_changed",
                Summary = operation == "Add" ? $"Added tag '{tag}'." : $"Removed tag '{tag}'.", CreatedAt = DateTime.UtcNow
            });
        }
        await db.SaveChangesAsync(ct);
        return new BulkConversationUpdateResponse(conversations.Count);
    }

    private static bool AddTag(List<string> tags, string tag)
    {
        if (tags.Any(x => string.Equals(x, tag, StringComparison.OrdinalIgnoreCase))) return false;
        tags.Add(tag);
        return true;
    }

    private static bool RemoveTag(List<string> tags, string tag) =>
        tags.RemoveAll(x => string.Equals(x, tag, StringComparison.OrdinalIgnoreCase)) > 0;

    public async Task<BulkConversationUpdateResponse> BulkUpdateStatusAsync(Guid organizationId, IReadOnlyList<Guid> ids, Guid actorUserId, ConversationStatus status, CancellationToken ct)
    {
        if (!Enum.IsDefined(status)) throw new BusinessRuleException("The requested conversation status is invalid.");
        var conversations = await GetBulkConversationsAsync(organizationId, ids, ct);
        foreach (var conversation in conversations.Where(x => x.Status != status))
        {
            var previous = conversation.Status;
            conversation.Status = status;
            AddBulkAudit(organizationId, conversation.Id, actorUserId, "status_changed", $"Changed status from {previous} to {status}.");
        }
        await db.SaveChangesAsync(ct);
        return new BulkConversationUpdateResponse(conversations.Count);
    }

    public async Task<BulkConversationUpdateResponse> BulkUpdatePriorityAsync(Guid organizationId, IReadOnlyList<Guid> ids, Guid actorUserId, ConversationPriority priority, CancellationToken ct)
    {
        if (!Enum.IsDefined(priority)) throw new BusinessRuleException("The requested conversation priority is invalid.");
        var conversations = await GetBulkConversationsAsync(organizationId, ids, ct);
        foreach (var conversation in conversations.Where(x => x.Priority != priority))
        {
            var previous = conversation.Priority;
            conversation.Priority = priority;
            AddBulkAudit(organizationId, conversation.Id, actorUserId, "priority_changed", $"Changed priority from {previous} to {priority}.");
        }
        await db.SaveChangesAsync(ct);
        return new BulkConversationUpdateResponse(conversations.Count);
    }

    private async Task<List<Conversation>> GetBulkConversationsAsync(Guid organizationId, IReadOnlyList<Guid> ids, CancellationToken ct)
    {
        var distinctIds = ids.Distinct().ToArray();
        if (distinctIds.Length is 0 or > 100) throw new BusinessRuleException("Select between 1 and 100 conversations.");
        var conversations = await db.Conversations.Where(x => x.OrganizationId == organizationId && distinctIds.Contains(x.Id)).ToListAsync(ct);
        if (conversations.Count != distinctIds.Length) throw new ResourceNotFoundException("One or more conversations were not found.");
        return conversations;
    }

    private void AddBulkAudit(Guid organizationId, Guid conversationId, Guid actorUserId, string eventType, string summary) =>
        db.ConversationAuditEvents.Add(new ConversationAuditEvent
        {
            Id = Guid.NewGuid(), OrganizationId = organizationId, ConversationId = conversationId,
            ActorUserId = actorUserId, EventType = eventType, Summary = summary, CreatedAt = DateTime.UtcNow
        });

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
