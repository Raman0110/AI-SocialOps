using Microsoft.EntityFrameworkCore;
using SocialOps.Api.Features.Conversations.Application.Dtos;
using SocialOps.Api.Features.Conversations.Domain;
using SocialOps.Api.Shared.Data;
using SocialOps.Api.Shared.Exceptions;

namespace SocialOps.Api.Features.Conversations.Application.Services;

public sealed class InternalNoteService(SocialOpsDbContext db)
{
    public async Task<IReadOnlyList<InternalNoteResponse>> GetAsync(Guid organizationId, Guid conversationId, CancellationToken ct)
    {
        if (!await db.Conversations.AnyAsync(x => x.Id == conversationId && x.OrganizationId == organizationId, ct))
            throw new ResourceNotFoundException("Conversation was not found.");

        return await db.InternalNotes.AsNoTracking()
            .Where(x => x.ConversationId == conversationId)
            .OrderBy(x => x.CreatedAt)
            .Select(x => new InternalNoteResponse(x.Id, x.ConversationId, x.AuthorUserId, x.Author.Name, x.Content, x.CreatedAt))
            .ToListAsync(ct);
    }

    public async Task<InternalNoteResponse> AddAsync(Guid organizationId, Guid conversationId, Guid authorId, string content, CancellationToken ct)
    {
        if (!await db.Conversations.AnyAsync(x => x.Id == conversationId && x.OrganizationId == organizationId, ct))
            throw new ResourceNotFoundException("Conversation was not found.");
        if (!await db.OrganizationMemberships.AnyAsync(x => x.OrganizationId == organizationId && x.UserId == authorId, ct))
            throw new TenantAccessDeniedException("You are not a member of this workspace.");

        var trimmed = content?.Trim() ?? string.Empty;
        if (trimmed.Length is < 1 or > 5000)
            throw new BusinessRuleException("An internal note must contain between 1 and 5000 characters.");

        var note = new InternalNote { Id = Guid.NewGuid(), ConversationId = conversationId, AuthorUserId = authorId, Content = trimmed };
        db.InternalNotes.Add(note);
        db.ConversationAuditEvents.Add(new ConversationAuditEvent
        {
            Id = Guid.NewGuid(), OrganizationId = organizationId, ConversationId = conversationId,
            ActorUserId = authorId, EventType = "internal_note_added", Summary = "Added an internal note.", CreatedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);
        var name = await db.Users.Where(x => x.Id == authorId).Select(x => x.Name).SingleAsync(ct);
        return new InternalNoteResponse(note.Id, conversationId, authorId, name, trimmed, note.CreatedAt);
    }
}
