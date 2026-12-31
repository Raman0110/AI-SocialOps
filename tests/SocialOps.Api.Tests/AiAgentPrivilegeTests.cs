using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SocialOps.Api.Features.Identity.Application.Dtos;
using SocialOps.Api.Shared.Data;

namespace SocialOps.Api.Tests;

// What the AI service could do with its own credential if it were taken over.
public sealed class AiAgentPrivilegeTests : IClassFixture<ApiFactory>
{
    private readonly ApiFactory _factory;

    public AiAgentPrivilegeTests(ApiFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData(ApiFactory.AiAgentKeyA)]
    // Keys configured before the AiAgent role existed have the Agent role.
    [InlineData(ApiFactory.KeyA)]
    [InlineData(ApiFactory.AdminKeyA)]
    public async Task No_machine_key_can_review_what_the_ai_proposed(string key)
    {
        using var client = await _factory.CreateClientWithKeyAsync(key);
        var actionId = await ProposeTicketAsync();

        var approve = await client.PostAsync($"/api/agent-actions/{actionId}/approve", null);
        var reject = await client.PostAsync($"/api/agent-actions/{actionId}/reject", null);

        Assert.Equal(HttpStatusCode.Forbidden, approve.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, reject.StatusCode);
    }

    [Fact]
    public async Task Ai_credential_reaches_its_tools_and_nothing_else()
    {
        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.AiAgentKeyA);
        var conversation = $"/api/conversations/{_factory.ConversationA}";

        var tool = await client.GetAsync($"/internal/agent-tools/conversations/{_factory.ConversationA}/history");
        var send = await client.PostAsJsonAsync($"{conversation}/messages", new { content = "Sent without a person" });
        var read = await client.GetAsync("/api/conversations");
        var customers = await client.GetAsync("/api/customers");

        Assert.Equal(HttpStatusCode.OK, tool.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, send.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, read.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, customers.StatusCode);
    }

    [Fact]
    public async Task Person_approves_once_and_the_log_names_them()
    {
        var actionId = await ProposeTicketAsync();
        using var client = _factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { email = ApiFactory.UserEmail, password = ApiFactory.UserPassword, organizationId = ApiFactory.OrgA });
        var session = await login.Content.ReadFromJsonAsync<AuthSessionResponse>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);

        var first = await client.PostAsync($"/api/agent-actions/{actionId}/approve", null);
        var second = await client.PostAsync($"/api/agent-actions/{actionId}/approve", null);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, second.StatusCode);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SocialOpsDbContext>();
        var entry = await db.SecurityEvents.SingleAsync(x => x.EventType == "ai_action_approved");
        Assert.Equal(ApiFactory.UserId, entry.UserId);
        Assert.Contains(actionId.ToString(), entry.Summary);
    }

    private async Task<Guid> ProposeTicketAsync()
    {
        using var agent = await _factory.CreateClientWithKeyAsync(ApiFactory.AiAgentKeyA);
        var response = await agent.PostAsJsonAsync(
            $"/internal/agent-tools/conversations/{_factory.ConversationA}/ticket-proposals",
            new { title = "Damaged order", description = "Arrived broken", priority = 1 });
        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("actionId").GetGuid();
    }
}
