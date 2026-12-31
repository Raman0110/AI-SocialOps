using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SocialOps.Api.Features.Security.Application;
using SocialOps.Api.Features.Security.Domain;
using SocialOps.Api.Shared.Data;

namespace SocialOps.Api.Tests;

public sealed class SecurityEventLogTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    private SecurityEventLog Log => _factory.Services.GetRequiredService<SecurityEventLog>();

    [Fact]
    public async Task Untouched_log_verifies_even_after_parallel_writes()
    {
        await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Log.RecordAsync("test", null, null, $"Event {i}")));

        var result = await Log.VerifyAsync(default);

        Assert.True(result.Valid);
        Assert.Equal(8, result.EventsChecked);
    }

    [Theory]
    [InlineData("edit")]
    [InlineData("delete")]
    [InlineData("reassign")]
    [InlineData("backdate")]
    public async Task Tampering_directly_in_the_database_is_detected(string attack)
    {
        for (var i = 1; i <= 4; i++)
        {
            await Log.RecordAsync("test", ApiFactory.OrgA, ApiFactory.UserId, $"Event {i}");
        }

        await using (var scope = _factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SocialOpsDbContext>();
            var target = await db.SecurityEvents.SingleAsync(x => x.Sequence == 2);
            Tamper(db, target, attack);
            await db.SaveChangesAsync();
        }

        var result = await Log.VerifyAsync(default);

        Assert.False(result.Valid);
        Assert.Equal(2, result.FirstInvalidSequence);
    }

    [Fact]
    public async Task Admins_see_only_their_workspaces_events_and_agents_see_none()
    {
        using var admin = await _factory.CreateClientWithKeyAsync(ApiFactory.AdminKeyA);
        using var agent = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyA);
        await Log.RecordAsync("test", ApiFactory.OrgA, null, "Ours");
        await Log.RecordAsync("test", ApiFactory.OrgB, null, "Theirs");

        var events = await admin.GetFromJsonAsync<List<SecurityEventResponse>>("/api/security/events");
        var verification = await admin.GetFromJsonAsync<JsonElement>("/api/security/events/verification");

        Assert.Equal("Ours", Assert.Single(events!).Summary);
        Assert.True(verification.GetProperty("valid").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await agent.GetAsync("/api/security/events")).StatusCode);
    }

    private static void Tamper(SocialOpsDbContext db, SecurityEvent target, string attack)
    {
        switch (attack)
        {
            case "edit": target.Summary = "Nothing happened"; break;
            case "delete": db.SecurityEvents.Remove(target); break;
            case "reassign": target.UserId = Guid.NewGuid(); break;
            case "backdate": target.OccurredAt = target.OccurredAt.AddDays(-1); break;
        }
    }
}
