using SocialOps.Api.Features.Conversations.Domain;
using SocialOps.Api.Features.SocialAccounts.Domain;

namespace SocialOps.Api.Features.Conversations.Application.Dtos;

public sealed record InboxQuery(
    string? Search = null,
    SocialPlatform? Platform = null,
    ConversationStatus? Status = null,
    ConversationPriority? Priority = null,
    string? Tag = null,
    AssigneeFilter? Assignee = null,
    int Page = 1,
    int PageSize = InboxQuery.DefaultPageSize)
{
    public const int DefaultPageSize = 25;
    public const int MaxPageSize = 100;
}

public sealed record InboxPageResponse(IReadOnlyList<GetInboxResponse> Items, int Total, int Page, int PageSize);

public sealed record InboxSummaryResponse(
    int Total,
    IReadOnlyDictionary<ConversationStatus, int> ByStatus,
    IReadOnlyDictionary<SocialPlatform, int> ByPlatform);
