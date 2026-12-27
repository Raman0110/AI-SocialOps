using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using SocialOps.Api.Features.Conversations.Application.Dtos;
using SocialOps.Api.Features.Conversations.Domain;
using SocialOps.Api.Features.SocialAccounts.Domain;
using SocialOps.Api.Shared.Data;

namespace SocialOps.Api.Tests;

// A factory per test: conversations are shared state.
public sealed class InboxTests : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Pages_newest_first_with_the_total_of_all_matches()
    {
        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyA);
        var older = await AddConversationAsync(Start.AddDays(1));
        var newer = await AddConversationAsync(Start.AddDays(2));

        // The seeded conversation has no messages and sorts by its creation time, which is later.
        var first = await InboxAsync(client, "?pageSize=2");
        var second = await InboxAsync(client, "?pageSize=2&page=2");

        Assert.Equal(3, first.Total);
        Assert.Equal([_factory.ConversationA, newer], first.Items.Select(x => x.Id));
        Assert.Equal([older], second.Items.Select(x => x.Id));
    }

    [Fact]
    public async Task Returns_only_the_latest_message()
    {
        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyA);
        var id = await AddConversationAsync(Start, "first", "second", "latest");

        var item = Assert.Single((await InboxAsync(client, "?search=latest")).Items);

        Assert.Equal(id, item.Id);
        Assert.Equal("latest", item.LastMessage);
        Assert.Equal(Start.AddMinutes(2), item.LastMessageAt);
    }

    // Tag queries are not covered here: the in-memory provider cannot query array columns.
    [Theory]
    [InlineData("search=CUSTOMER a", 2)]
    [InlineData("search=user_a", 2)]
    [InlineData("search=refund", 1)]
    [InlineData("search=hello", 0)] // only an earlier message says this
    [InlineData("status=Escalated", 1)]
    [InlineData("priority=Urgent", 1)]
    [InlineData("platform=Instagram", 2)]
    [InlineData("platform=WhatsApp", 0)]
    [InlineData("status=Escalated&priority=Low", 0)]
    public async Task Filters_on_the_server(string query, int expected)
    {
        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyA);
        var id = await AddConversationAsync(Start, "hello", "I want a refund");
        await UpdateAsync(id, x =>
        {
            x.Status = ConversationStatus.Escalated;
            x.Priority = ConversationPriority.Urgent;
        });

        Assert.Equal(expected, (await InboxAsync(client, $"?{query}")).Total);
    }

    [Fact]
    public async Task Page_size_is_capped()
    {
        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyA);

        var page = await InboxAsync(client, "?pageSize=100000&page=-3");

        Assert.Equal(InboxQuery.MaxPageSize, page.PageSize);
        Assert.Equal(1, page.Page);
    }

    [Fact]
    public async Task Summary_covers_only_the_current_organization()
    {
        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyA);
        var id = await AddConversationAsync(Start);
        await UpdateAsync(id, x => x.Status = ConversationStatus.Resolved);

        var summary = await client.GetFromJsonAsync<InboxSummaryResponse>("/api/conversations/summary", Json);

        Assert.Equal(2, summary!.Total);
        Assert.Equal(1, summary.ByStatus[ConversationStatus.Open]);
        Assert.Equal(1, summary.ByStatus[ConversationStatus.Resolved]);
        Assert.Equal(2, summary.ByPlatform[SocialPlatform.Instagram]);
    }

    // Adds a conversation for organization A's seeded customer, with one message a minute.
    private async Task<Guid> AddConversationAsync(DateTime startedAt, params string[] messages)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SocialOpsDbContext>();
        var seeded = (await db.Conversations.FindAsync(_factory.ConversationA))!;
        var conversation = new Conversation
        {
            Id = Guid.NewGuid(),
            OrganizationId = seeded.OrganizationId,
            CustomerId = seeded.CustomerId,
            SocialAccountId = seeded.SocialAccountId,
            SocialIdentityId = seeded.SocialIdentityId,
            CreatedAt = startedAt,
            LastMessageAt = messages.Length == 0 ? startedAt : startedAt.AddMinutes(messages.Length - 1)
        };
        db.Conversations.Add(conversation);
        db.Messages.AddRange(messages.Select((content, index) => new Message
        {
            Id = Guid.NewGuid(),
            ConversationId = conversation.Id,
            Direction = MessageDirection.Inbound,
            SenderType = MessageSenderType.Customer,
            Content = content,
            SentAt = startedAt.AddMinutes(index)
        }));
        await db.SaveChangesAsync();
        return conversation.Id;
    }

    private async Task UpdateAsync(Guid conversationId, Action<Conversation> change)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SocialOpsDbContext>();
        change((await db.Conversations.FindAsync(conversationId))!);
        await db.SaveChangesAsync();
    }

    private static async Task<InboxPageResponse> InboxAsync(HttpClient client, string query) =>
        (await client.GetFromJsonAsync<InboxPageResponse>($"/api/conversations{query}", Json))!;
}
