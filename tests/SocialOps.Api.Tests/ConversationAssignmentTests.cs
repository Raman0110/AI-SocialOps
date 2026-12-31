using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using SocialOps.Api.Features.Conversations.Application.Dtos;
using SocialOps.Api.Features.Identity.Domain;
using SocialOps.Api.Shared.Data;

namespace SocialOps.Api.Tests;

// A factory per test: assignments are shared state.
public sealed class ConversationAssignmentTests : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Operator_can_assign_a_member_and_see_the_owner()
    {
        using var client = await _factory.SignInAsync(ApiFactory.OrgA);

        var response = await AssignAsync(client, _factory.ConversationA, ApiFactory.UserId);

        response.EnsureSuccessStatusCode();
        var inbox = Assert.Single(await InboxAsync(client));
        Assert.Equal(ApiFactory.UserId, inbox.AssignedToUserId);
        Assert.Equal("Test Owner", inbox.AssignedToName);

        var detail = await client.GetFromJsonAsync<GetConversationResponse>(
            $"/api/conversations/{_factory.ConversationA}", Json);
        Assert.Equal(ApiFactory.UserId, detail!.AssignedToUserId);
        Assert.Equal("Test Owner", detail.AssignedToName);
    }

    [Fact]
    public async Task Operator_can_unassign()
    {
        using var client = await _factory.SignInAsync(ApiFactory.OrgA);
        (await AssignAsync(client, _factory.ConversationA, ApiFactory.UserId)).EnsureSuccessStatusCode();

        var response = await client.DeleteAsync($"/api/conversations/{_factory.ConversationA}/assignee");

        response.EnsureSuccessStatusCode();
        Assert.Null(Assert.Single(await InboxAsync(client)).AssignedToUserId);
    }

    [Fact]
    public async Task Viewer_cannot_be_assigned()
    {
        // The test owner is only a Viewer in organization B.
        await _factory.AddMemberAsync(ApiFactory.OrgB, "agent@example.com", MembershipRole.Agent);
        using var client = await _factory.SignInAsync(ApiFactory.OrgB, "agent@example.com");

        var response = await AssignAsync(client, _factory.ConversationB, ApiFactory.UserId);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Member_of_another_organization_cannot_be_assigned()
    {
        var outsider = await _factory.AddMemberAsync(ApiFactory.OrgB, "outsider@example.com", MembershipRole.Agent);
        using var client = await _factory.SignInAsync(ApiFactory.OrgA);

        var response = await AssignAsync(client, _factory.ConversationA, outsider.UserId);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Inactive_user_cannot_be_assigned()
    {
        await _factory.AddMemberAsync(ApiFactory.OrgA, "agent@example.com", MembershipRole.Agent);
        using var client = await _factory.SignInAsync(ApiFactory.OrgA, "agent@example.com");
        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SocialOpsDbContext>();
            (await db.Users.FindAsync(ApiFactory.UserId))!.IsActive = false;
            await db.SaveChangesAsync();
        }

        var response = await AssignAsync(client, _factory.ConversationA, ApiFactory.UserId);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Cannot_assign_another_organizations_conversation()
    {
        using var client = await _factory.SignInAsync(ApiFactory.OrgA);

        var assign = await AssignAsync(client, _factory.ConversationB, ApiFactory.UserId);
        var unassign = await client.DeleteAsync($"/api/conversations/{_factory.ConversationB}/assignee");

        Assert.Equal(HttpStatusCode.Forbidden, assign.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, unassign.StatusCode);
    }

    [Fact]
    public async Task Viewer_can_list_assignees_but_cannot_assign()
    {
        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.ViewerKeyA);

        var list = await client.GetAsync("/api/conversations/assignees");
        var assign = await AssignAsync(client, _factory.ConversationA, ApiFactory.UserId);
        var unassign = await client.DeleteAsync($"/api/conversations/{_factory.ConversationA}/assignee");

        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, assign.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, unassign.StatusCode);
    }

    [Fact]
    public async Task Assignees_are_the_operators_of_the_current_organization()
    {
        var agent = await _factory.AddMemberAsync(ApiFactory.OrgA, "agent@example.com", MembershipRole.Agent);
        await _factory.AddMemberAsync(ApiFactory.OrgA, "viewer@example.com", MembershipRole.Viewer);
        await _factory.AddMemberAsync(ApiFactory.OrgB, "outsider@example.com", MembershipRole.Agent);
        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyA);

        var assignees = await client.GetFromJsonAsync<List<AssignableMemberResponse>>(
            "/api/conversations/assignees", Json);

        Assert.Equal(
            new[] { agent.UserId, ApiFactory.UserId }.Order(),
            assignees!.Select(x => x.UserId).Order());
    }

    [Fact]
    public async Task Inbox_can_be_filtered_by_assignee()
    {
        var agent = await _factory.AddMemberAsync(ApiFactory.OrgA, "agent@example.com", MembershipRole.Agent);
        using var client = await _factory.SignInAsync(ApiFactory.OrgA);
        (await AssignAsync(client, _factory.ConversationA, agent.UserId)).EnsureSuccessStatusCode();

        Assert.Single(await InboxAsync(client, $"?assignee={agent.UserId}"));
        Assert.Empty(await InboxAsync(client, $"?assignee={ApiFactory.UserId}"));
        Assert.Empty(await InboxAsync(client, "?assignee=unassigned"));

        (await client.DeleteAsync($"/api/conversations/{_factory.ConversationA}/assignee")).EnsureSuccessStatusCode();

        Assert.Single(await InboxAsync(client, "?assignee=unassigned"));
        Assert.Empty(await InboxAsync(client, $"?assignee={agent.UserId}"));
    }

    [Fact]
    public async Task Assignee_me_means_the_signed_in_user()
    {
        using var client = await _factory.SignInAsync(ApiFactory.OrgA);

        Assert.Empty(await InboxAsync(client, "?assignee=me"));
        (await AssignAsync(client, _factory.ConversationA, ApiFactory.UserId)).EnsureSuccessStatusCode();

        Assert.Single(await InboxAsync(client, "?assignee=me"));
    }

    [Theory]
    [InlineData("me")]
    [InlineData("nobody")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task Unusable_assignee_filter_is_rejected_for_api_keys(string value)
    {
        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyA);

        var response = await client.GetAsync($"/api/conversations?assignee={value}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("remove")]
    [InlineData("demote")]
    public async Task Losing_operator_access_releases_assigned_conversations(string change)
    {
        var agent = await _factory.AddMemberAsync(ApiFactory.OrgA, "agent@example.com", MembershipRole.Agent);
        using var admin = await _factory.SignInAsync(ApiFactory.OrgA);
        (await AssignAsync(admin, _factory.ConversationA, agent.UserId)).EnsureSuccessStatusCode();

        var response = change == "remove"
            ? await admin.DeleteAsync($"/api/memberships/{agent.Id}")
            : await admin.PatchAsJsonAsync($"/api/memberships/{agent.Id}/role", new { role = "Viewer" });

        response.EnsureSuccessStatusCode();
        Assert.Null(Assert.Single(await InboxAsync(admin)).AssignedToUserId);
    }

    [Fact]
    public async Task Machine_credentials_are_refused_changes_that_are_audited_against_a_person()
    {
        using var agent = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyA);
        using var admin = await _factory.CreateClientWithKeyAsync(ApiFactory.AdminKeyA);
        var conversation = $"/api/conversations/{_factory.ConversationA}";
        var ids = new[] { _factory.ConversationA };

        var responses = new[]
        {
            await AssignAsync(agent, _factory.ConversationA, ApiFactory.UserId),
            await agent.DeleteAsync($"{conversation}/assignee"),
            await agent.PatchAsJsonAsync($"{conversation}/status", new { status = "Resolved" }),
            await agent.PatchAsJsonAsync($"{conversation}/priority", new { priority = "High" }),
            await agent.PatchAsJsonAsync($"{conversation}/tags", new { tags = new[] { "vip" } }),
            await agent.PostAsJsonAsync($"{conversation}/notes", new { content = "Note" }),
            await agent.PatchAsJsonAsync("/api/conversations/bulk/assignee", new { conversationIds = ids, userId = ApiFactory.UserId }),
            await agent.PatchAsJsonAsync("/api/conversations/bulk/status", new { conversationIds = ids, status = "Resolved" }),
            await agent.PatchAsJsonAsync("/api/conversations/bulk/priority", new { conversationIds = ids, priority = "High" }),
            await agent.PatchAsJsonAsync("/api/conversations/bulk/tags", new { conversationIds = ids, tag = "vip", operation = "Add" }),
            await admin.PostAsJsonAsync("/api/memberships", new
            {
                name = "New",
                email = "new@example.com",
                temporaryPassword = "StrongPassword123!",
                role = "Agent"
            })
        };

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode));
    }

    private static Task<HttpResponseMessage> AssignAsync(HttpClient client, Guid conversationId, Guid userId) =>
        client.PutAsJsonAsync($"/api/conversations/{conversationId}/assignee", new { userId });

    private static async Task<IReadOnlyList<GetInboxResponse>> InboxAsync(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<InboxPageResponse>($"/api/conversations{query}", Json))!.Items;
}
