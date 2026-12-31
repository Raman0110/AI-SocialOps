using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SocialOps.Api.Features.Conversations.Application.Dtos;
using SocialOps.Api.Features.Conversations.Application.Services;
using SocialOps.Api.Features.Conversations.Domain;
using SocialOps.Api.Features.OutboundMessages.Application.Abstractions;
using SocialOps.Api.Shared.Data;

namespace SocialOps.Api.Tests;

// A factory per test: the clock and the delivery queue are shared state.
public sealed class MessageDeliveryTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Temporary_failure_is_retried_automatically_once_it_is_due()
    {
        _factory.Sender.Behavior = _ => OutboundSendResult.FailedTemporarily("Rate limited.");

        var body = await PostReplyAsync();

        Assert.Equal("Pending", body.GetProperty("deliveryStatus").GetString());
        Assert.Equal("Rate limited.", body.GetProperty("deliveryError").GetString());
        Assert.NotEqual(JsonValueKind.Null, body.GetProperty("nextDeliveryAttemptAt").ValueKind);

        _factory.Sender.Reset();
        await RunWorkerAsync();
        Assert.Empty(_factory.Sender.Sent);

        _factory.Clock.Advance(TimeSpan.FromSeconds(31));
        await RunWorkerAsync();

        Assert.Equal("acct-a", Assert.Single(_factory.Sender.Sent).ExternalAccountId);
        var message = await GetMessageAsync(body.GetProperty("id").GetGuid());
        Assert.Equal(MessageDeliveryStatus.Sent, message.DeliveryStatus);
        Assert.Null(message.DeliveryError);
        Assert.Null(message.NextDeliveryAttemptAt);
        Assert.Equal(2, message.DeliveryAttempts);
    }

    [Fact]
    public async Task Automatic_retries_give_up_after_four_attempts()
    {
        _factory.Sender.Behavior = _ => OutboundSendResult.FailedTemporarily("Rate limited.");
        var body = await PostReplyAsync();

        for (var run = 0; run < 6; run++)
        {
            _factory.Clock.Advance(TimeSpan.FromMinutes(11));
            await RunWorkerAsync();
        }

        Assert.Equal(4, _factory.Sender.Sent.Count);
        var message = await GetMessageAsync(body.GetProperty("id").GetGuid());
        Assert.Equal(MessageDeliveryStatus.Failed, message.DeliveryStatus);
        Assert.Equal("Rate limited.", message.DeliveryError);
        Assert.Null(message.NextDeliveryAttemptAt);
    }

    [Fact]
    public async Task Permanent_failure_is_not_retried_automatically()
    {
        _factory.Sender.Behavior = _ => OutboundSendResult.Failed("Outside the messaging window.");
        await PostReplyAsync();

        _factory.Clock.Advance(TimeSpan.FromHours(1));
        await RunWorkerAsync();

        Assert.Single(_factory.Sender.Sent);
    }

    [Fact]
    public async Task Interrupted_send_becomes_a_failure_the_operator_can_retry()
    {
        var body = await PostReplyAsync();
        var id = body.GetProperty("id").GetGuid();
        await WithDbAsync(async db =>
        {
            // What a crash between claiming and recording the result leaves behind.
            (await db.Messages.FindAsync(id))!.DeliveryStatus = MessageDeliveryStatus.Pending;
            await db.SaveChangesAsync();
        });
        _factory.Sender.Reset();

        await RunWorkerAsync();
        Assert.Equal(MessageDeliveryStatus.Pending, (await GetMessageAsync(id)).DeliveryStatus);

        _factory.Clock.Advance(TimeSpan.FromMinutes(6));
        await RunWorkerAsync();

        var message = await GetMessageAsync(id);
        Assert.Equal(MessageDeliveryStatus.Failed, message.DeliveryStatus);
        Assert.Contains("may already have arrived", message.DeliveryError);
        Assert.Empty(_factory.Sender.Sent);

        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyA);
        var retry = await client.PostAsync(
            $"/api/conversations/{_factory.ConversationA}/messages/{id}/retry", null);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Single(_factory.Sender.Sent);
    }

    [Fact]
    public async Task Only_one_of_two_simultaneous_senders_can_claim_a_message()
    {
        _factory.Sender.Behavior = _ => OutboundSendResult.Failed("Failed.");
        var id = (await PostReplyAsync()).GetProperty("id").GetGuid();

        await using var first = _factory.Services.CreateAsyncScope();
        await using var second = _factory.Services.CreateAsyncScope();
        var firstMessage = await Db(first).Messages.SingleAsync(x => x.Id == id);
        var secondMessage = await Db(second).Messages.SingleAsync(x => x.Id == id);

        Assert.True(await Delivery(first).TryClaimAsync(firstMessage, default));
        Assert.False(await Delivery(second).TryClaimAsync(secondMessage, default));
    }

    [Fact]
    public async Task Outcome_is_recorded_even_when_the_caller_disconnects_during_the_send()
    {
        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyA);
        using var disconnect = new CancellationTokenSource();
        _factory.Sender.Behavior = _ =>
        {
            disconnect.Cancel();
            return OutboundSendResult.Sent("mid.1");
        };

        await using var scope = _factory.Services.CreateAsyncScope();
        var response = await scope.ServiceProvider.GetRequiredService<MessageService>().AddAsync(
            _factory.ConversationA,
            new AddMessageRequest(MessageDirection.Outbound, MessageSenderType.HumanAgent, "Hello", null),
            disconnect.Token);

        var message = await GetMessageAsync(response.Id);
        Assert.Equal(MessageDeliveryStatus.Sent, message.DeliveryStatus);
        Assert.Equal("mid.1", message.ExternalMessageId);
    }

    [Fact]
    public async Task Reply_updates_when_the_conversation_was_last_active()
    {
        var body = await PostReplyAsync();

        await WithDbAsync(async db =>
        {
            var conversation = await db.Conversations.SingleAsync(x => x.Id == _factory.ConversationA);
            Assert.Equal(body.GetProperty("sentAt").GetDateTime(), conversation.LastMessageAt);
        });
    }

    private async Task<JsonElement> PostReplyAsync()
    {
        using var client = await _factory.CreateClientWithKeyAsync(ApiFactory.KeyA);
        var response = await client.PostAsJsonAsync($"/api/conversations/{_factory.ConversationA}/messages", new
        {
            direction = "Outbound",
            senderType = "HumanAgent",
            content = "Thanks for reaching out!"
        });
        response.EnsureSuccessStatusCode();

        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

    private async Task RunWorkerAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await Delivery(scope).FailInterruptedAsync(default);
        await Delivery(scope).RetryDueAsync(default);
    }

    private async Task<Message> GetMessageAsync(Guid id)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        return await Db(scope).Messages.AsNoTracking().SingleAsync(x => x.Id == id);
    }

    private async Task WithDbAsync(Func<SocialOpsDbContext, Task> action)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await action(Db(scope));
    }

    private static SocialOpsDbContext Db(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<SocialOpsDbContext>();

    private static MessageDeliveryService Delivery(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<MessageDeliveryService>();
}
