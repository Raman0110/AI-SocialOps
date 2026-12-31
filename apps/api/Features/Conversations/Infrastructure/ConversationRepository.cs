using Microsoft.EntityFrameworkCore;
using SocialOps.Api.Features.Conversations.Application.Abstractions;
using SocialOps.Api.Features.Conversations.Application.Dtos;
using SocialOps.Api.Features.Conversations.Domain;
using SocialOps.Api.Shared.Data;

namespace SocialOps.Api.Features.Conversations.Infrastructure
{
    public class ConversationRepository:IConversationRepository
    {
        private readonly SocialOpsDbContext _dbContext;
        private readonly DbSet<Conversation> _dbSet;

        public ConversationRepository(SocialOpsDbContext dbContext)
        {
            _dbContext = dbContext;
            _dbSet = dbContext.Set<Conversation>();
        }

        public async Task AddAsync(Conversation conversation, CancellationToken cancellationToken = default)
        {
            await _dbSet.AddAsync(conversation, cancellationToken);
        }

        public async Task<Conversation?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
        {
            return await _dbSet
                .AsNoTracking()
                .Include(x => x.Customer)
                .Include(x => x.SocialIdentity)
                .Include(x => x.SocialAccount)
                .Include(x => x.AssignedToUser)
                .Include(x => x.Messages)
                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        }

        public Task<Conversation?> GetTrackedAsync(Guid id, CancellationToken cancellationToken = default) =>
            _dbSet.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

        public async Task<IReadOnlyList<Conversation>> GetByOrganizationIdAsync(Guid organizationId, CancellationToken cancellationToken = default)
        {
            return await _dbSet
                .AsNoTracking()
                .Where(x => x.OrganizationId == organizationId)
                .Include(x => x.Customer)
                .Include(x => x.SocialIdentity)
                .Include(x => x.SocialAccount)
                .OrderByDescending(x => x.LastMessageAt ?? x.CreatedAt)
                .ToListAsync(cancellationToken);
        }
        public Task<Conversation?> GetExistingAsync(
            Guid socialAccountId,
            Guid socialIdentityId,
            string? externalConversationId,
            CancellationToken cancellationToken = default)
        {
            return _dbSet
                .FirstOrDefaultAsync(
                    x =>
                        x.SocialAccountId == socialAccountId &&
                        x.SocialIdentityId == socialIdentityId &&
                        x.ExternalConversationId == externalConversationId,
                    cancellationToken);
        }

        // Filters, sorts and pages in the database, and reads only the newest message of each row.
        public async Task<InboxPageResponse> GetInboxAsync(
            Guid organizationId,
            InboxQuery query,
            CancellationToken cancellationToken = default)
        {
            var page = Math.Max(query.Page, 1);
            var pageSize = Math.Clamp(query.PageSize, 1, InboxQuery.MaxPageSize);

            var conversations = _dbContext.Conversations
                .AsNoTracking()
                .Where(x => x.OrganizationId == organizationId);

            if (query.Assignee is not null)
            {
                var assigneeId = query.Assignee.UserId;
                conversations = conversations.Where(x => x.AssignedToUserId == assigneeId);
            }

            if (query.Status is { } status) conversations = conversations.Where(x => x.Status == status);
            if (query.Priority is { } priority) conversations = conversations.Where(x => x.Priority == priority);
            if (query.Platform is { } platform) conversations = conversations.Where(x => x.SocialIdentity.Platform == platform);

            if (!string.IsNullOrWhiteSpace(query.Tag))
            {
                var tag = query.Tag.Trim().ToLower();
                conversations = conversations.Where(x => x.Tags.Any(value => value.ToLower() == tag));
            }

            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var term = query.Search.Trim().ToLower();
                conversations = conversations.Where(x =>
                    x.Customer.Name.ToLower().Contains(term) ||
                    x.SocialIdentity.Username.ToLower().Contains(term) ||
                    x.Messages
                        .OrderByDescending(message => message.SentAt)
                        .Select(message => message.Content.ToLower())
                        .FirstOrDefault()!
                        .Contains(term));
            }

            var total = await conversations.CountAsync(cancellationToken);

            var items = await conversations
                .OrderByDescending(x => x.LastMessageAt ?? x.CreatedAt)
                .ThenBy(x => x.Id)
                .Skip((int)Math.Min((long)(page - 1) * pageSize, int.MaxValue))
                .Take(pageSize)
                .Select(x => new GetInboxResponse(
                    x.Id,
                    x.Customer.Name,
                    x.SocialIdentity.Platform,
                    x.SocialIdentity.Username,
                    x.SocialAccount.DisplayName,
                    x.Status,
                    x.Messages.OrderByDescending(m => m.SentAt).Select(m => m.Content).FirstOrDefault(),
                    x.Messages.OrderByDescending(m => m.SentAt).Select(m => (DateTime?)m.SentAt).FirstOrDefault(),
                    x.AssignedToUserId,
                    x.AssignedToUser != null ? x.AssignedToUser.Name : null,
                    x.Priority,
                    x.Tags))
                .ToListAsync(cancellationToken);

            return new InboxPageResponse(items, total, page, pageSize);
        }

        public async Task<InboxSummaryResponse> GetInboxSummaryAsync(
            Guid organizationId,
            CancellationToken cancellationToken = default)
        {
            var conversations = _dbContext.Conversations.Where(x => x.OrganizationId == organizationId);

            var byStatus = await conversations
                .GroupBy(x => x.Status)
                .Select(group => new { group.Key, Count = group.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

            var byPlatform = await conversations
                .GroupBy(x => x.SocialIdentity.Platform)
                .Select(group => new { group.Key, Count = group.Count() })
                .ToDictionaryAsync(x => x.Key, x => x.Count, cancellationToken);

            return new InboxSummaryResponse(byStatus.Values.Sum(), byStatus, byPlatform);
        }

        public async Task<IReadOnlyList<string>> GetTagsAsync(
            Guid organizationId,
            CancellationToken cancellationToken = default) =>
            await _dbContext.Conversations
                .Where(x => x.OrganizationId == organizationId)
                .SelectMany(x => x.Tags)
                .Distinct()
                .OrderBy(x => x)
                .ToListAsync(cancellationToken);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            return _dbContext.SaveChangesAsync(cancellationToken);
        }
    }
}
