using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using SocialOps.Api.Features.Identity.Application.Dtos;
using SocialOps.Api.Features.Tickets.Application.Dtos;
using SocialOps.Api.Features.Tickets.Domain;
using SocialOps.Api.Shared.Data;

namespace SocialOps.Api.Tests;

// A factory per test: tickets are shared state.
public sealed class TicketTests : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task List_shows_only_the_current_organizations_tickets()
    {
        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyA);
        var mine = await AddTicketAsync(ApiFactory.OrgA, _factory.ConversationA);
        await AddTicketAsync(ApiFactory.OrgB, _factory.ConversationB);

        var page = await ListAsync(client);

        var ticket = Assert.Single(page.Items);
        Assert.Equal(mine, ticket.Id);
        Assert.Equal(_factory.ConversationA, ticket.ConversationId);
        Assert.Equal("Customer a", ticket.CustomerName);
        Assert.Equal(1, page.Total);
    }

    [Fact]
    public async Task List_filters_by_status_and_pages()
    {
        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyA);
        await AddTicketAsync(ApiFactory.OrgA, _factory.ConversationA);
        await AddTicketAsync(ApiFactory.OrgA, _factory.ConversationA);
        await AddTicketAsync(ApiFactory.OrgA, _factory.ConversationA, TicketStatus.Closed);

        var page = await ListAsync(client, "?status=Open&pageSize=1&page=2");

        Assert.Equal(2, page.Total);
        Assert.Equal(TicketStatus.Open, Assert.Single(page.Items).Status);
    }

    [Fact]
    public async Task Operator_can_change_status_and_assignee_and_both_are_audited()
    {
        using var client = await SignInAsync();
        var id = await AddTicketAsync(ApiFactory.OrgA, _factory.ConversationA);

        (await client.PatchAsJsonAsync($"/api/tickets/{id}/status", new { status = "InProgress" })).EnsureSuccessStatusCode();
        (await client.PutAsJsonAsync($"/api/tickets/{id}/assignee", new { userId = ApiFactory.UserId })).EnsureSuccessStatusCode();

        var ticket = Assert.Single((await ListAsync(client, "?assignee=me")).Items);
        Assert.Equal(TicketStatus.InProgress, ticket.Status);
        Assert.Equal("Test Owner", ticket.AssignedToName);

        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SocialOpsDbContext>();
        Assert.Equal(
            ["ticket_assignment_changed", "ticket_status_changed"],
            db.ConversationAuditEvents.Select(x => x.EventType).OrderBy(x => x).ToArray());
    }

    [Fact]
    public async Task Cannot_change_another_organizations_ticket()
    {
        using var client = await SignInAsync();
        var id = await AddTicketAsync(ApiFactory.OrgB, _factory.ConversationB);

        var status = await client.PatchAsJsonAsync($"/api/tickets/{id}/status", new { status = "Closed" });
        var assign = await client.PutAsJsonAsync($"/api/tickets/{id}/assignee", new { userId = (Guid?)null });

        Assert.Equal(HttpStatusCode.NotFound, status.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, assign.StatusCode);
    }

    [Fact]
    public async Task Cannot_assign_someone_outside_the_workspace()
    {
        using var client = await SignInAsync();
        var id = await AddTicketAsync(ApiFactory.OrgA, _factory.ConversationA);

        var response = await client.PutAsJsonAsync($"/api/tickets/{id}/assignee", new { userId = Guid.NewGuid() });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Theory]
    [InlineData(ApiFactory.ViewerKeyA)]
    [InlineData(ApiFactory.KeyA)]
    public async Task Viewers_and_machine_keys_can_read_but_not_change_tickets(string key)
    {
        using var client = await _factory.CreateClientWithKeyAsync(key);
        var id = await AddTicketAsync(ApiFactory.OrgA, _factory.ConversationA);

        var list = await client.GetAsync("/api/tickets");
        var status = await client.PatchAsJsonAsync($"/api/tickets/{id}/status", new { status = "Closed" });

        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, status.StatusCode);
    }

    private async Task<HttpClient> SignInAsync()
    {
        var client = await _factory.CreateClientWithKeyAsync(null);
        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email = ApiFactory.UserEmail,
            password = ApiFactory.UserPassword,
            organizationId = ApiFactory.OrgA
        });
        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<AuthSessionResponse>(Json);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session!.AccessToken);
        return client;
    }

    private async Task<Guid> AddTicketAsync(Guid organizationId, Guid conversationId, TicketStatus status = TicketStatus.Open)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SocialOpsDbContext>();
        var ticket = new SupportTicket
        {
            Id = Guid.NewGuid(),
            OrganizationId = organizationId,
            ConversationId = conversationId,
            Title = "Damaged parcel",
            Description = "The box arrived crushed.",
            Priority = TicketPriority.High,
            Status = status
        };
        db.SupportTickets.Add(ticket);
        await db.SaveChangesAsync();
        return ticket.Id;
    }

    private static async Task<TicketPageResponse> ListAsync(HttpClient client, string query = "") =>
        (await client.GetFromJsonAsync<TicketPageResponse>($"/api/tickets{query}", Json))!;
}
