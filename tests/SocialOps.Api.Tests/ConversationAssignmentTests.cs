using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using SocialOps.Api.Features.Conversations.Application.Dtos;
using SocialOps.Api.Features.Identity.Application.Dtos;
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
        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyA);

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
        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyA);
        (await AssignAsync(client, _factory.ConversationA, ApiFactory.UserId)).EnsureSuccessStatusCode();

        var response = await client.DeleteAsync($"/api/conversations/{_factory.ConversationA}/assignee");

        response.EnsureSuccessStatusCode();
        Assert.Null(Assert.Single(await InboxAsync(client)).AssignedToUserId);
    }

    [Fact]
    public async Task Viewer_cannot_be_assigned()
    {
        // The test owner is only a Viewer in organization B.
        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyB);

        var response = await AssignAsync(client, _factory.ConversationB, ApiFactory.UserId);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Member_of_another_organization_cannot_be_assigned()
    {
        var outsider = await AddMemberAsync(ApiFactory.AdminKeyB, "outsider@example.com", "Agent");
        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyA);

        var response = await AssignAsync(client, _factory.ConversationA, outsider.UserId);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Inactive_user_cannot_be_assigned()
    {
        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyA);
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
        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyA);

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
        var agent = await AddMemberAsync(ApiFactory.AdminKeyA, "agent@example.com", "Agent");
        await AddMemberAsync(ApiFactory.AdminKeyA, "viewer@example.com", "Viewer");
        await AddMemberAsync(ApiFactory.AdminKeyB, "outsider@example.com", "Agent");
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
        var agent = await AddMemberAsync(ApiFactory.AdminKeyA, "agent@example.com", "Agent");
        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyA);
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
        using var client = await _factory.CreateClientWithKeyAsync(null);
        var login = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = ApiFactory.UserEmail,
            password = ApiFactory.UserPassword,
            organizationId = ApiFactory.OrgA
        });
        var session = await login.Content.ReadFromJsonAsync<AuthSessionResponse>();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", session!.AccessToken);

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
        var agent = await AddMemberAsync(ApiFactory.AdminKeyA, "agent@example.com", "Agent");
        using var admin = await _factory.CreateClientWithKeyAsync(ApiFactory.AdminKeyA);
        (await AssignAsync(admin, _factory.ConversationA, agent.UserId)).EnsureSuccessStatusCode();

        var response = change == "remove"
            ? await admin.DeleteAsync($"/api/memberships/{agent.Id}")
            : await admin.PatchAsJsonAsync($"/api/memberships/{agent.Id}/role", new { role = "Viewer" });

        response.EnsureSuccessStatusCode();
        Assert.Null(Assert.Single(await InboxAsync(admin)).AssignedToUserId);
    }

    private static Task<HttpResponseMessage> AssignAsync(HttpClient client, Guid conversationId, Guid userId) =>
        client.PutAsJsonAsync($"/api/conversations/{conversationId}/assignee", new { userId });

    private static async Task<IReadOnlyList<GetInboxResponse>> InboxAsync(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<InboxPageResponse>($"/api/conversations{query}", Json))!.Items;

    private async Task<MembershipResponse> AddMemberAsync(string adminKey, string email, string role)
    {
        using var client = await _factory.CreateClientWithKeyAsync(adminKey);
        var response = await client.PostAsJsonAsync("/api/memberships", new
        {
            name = email.Split('@')[0],
            email,
            temporaryPassword = "StrongPassword123!",
            role
        });
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<MembershipResponse>(Json))!;
    }
}
