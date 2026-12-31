using Microsoft.EntityFrameworkCore;
using SocialOps.Api.Features.Conversations.Domain;
using SocialOps.Api.Features.OutboundMessages.Application.Abstractions;
using SocialOps.Api.Features.OutboundMessages.Application.Services;
using SocialOps.Api.Shared.Data;

namespace SocialOps.Api.Features.Conversations.Application.Services;

// Owns the delivery state of outbound messages. Every send is claimed in the database first
// (BeginAttempt + save), so a crash leaves a trace and the same attempt cannot run twice.
public sealed class MessageDeliveryService(
    SocialOpsDbContext db,
    OutboundMessageDispatcher dispatcher,
    TimeProvider clock,
    ILogger<MessageDeliveryService> logger)
{
    // Wait before the 2nd, 3rd and 4th attempt. After that the message is Failed.
    private static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromSeconds(30),
        TimeSpan.FromMinutes(2),
        TimeSpan.FromMinutes(10)
    ];

    // Far longer than any sender's timeout, so a send that is still running is never touched.
    private static readonly TimeSpan InterruptedAfter = TimeSpan.FromMinutes(5);

    private const int BatchSize = 50;
    private const int MaxErrorLength = 500;

    private DateTime UtcNow => clock.GetUtcNow().UtcDateTime;

    public void BeginAttempt(Message message)
    {
        message.DeliveryStatus = MessageDeliveryStatus.Pending;
        message.DeliveryError = null;
        message.DeliveryAttempts += 1;
        message.LastDeliveryAttemptAt = UtcNow;
        message.NextDeliveryAttemptAt = null;
    }

    // False when someone else claimed the message since it was read.
    public async Task<bool> TryClaimAsync(Message message, CancellationToken cancellationToken)
    {
        BeginAttempt(message);

        return await TrySaveAsync(cancellationToken);
    }

    // Takes no cancellation token on purpose: once the platform may have accepted the message,
    // a closed browser tab must not stop us from recording the outcome.
    public async Task SendAsync(Conversation conversation, Message message)
    {
        var result = await dispatcher.SendAsync(
            conversation.SocialAccount.Platform,
            new OutboundMessage(
                conversation.SocialAccount.ExternalAccountId,
                conversation.SocialIdentity.ExternalUserId,
                conversation.ExternalConversationId,
                message.Content),
            CancellationToken.None);

        if (result.Success)
        {
            message.DeliveryStatus = MessageDeliveryStatus.Sent;
            message.DeliveryError = null;
            message.ExternalMessageId ??= result.ExternalMessageId;
        }
        else
        {
            var error = result.Error ?? "Delivery failed.";
            var willRetry = result.Retryable && message.DeliveryAttempts <= RetryDelays.Length;

            message.DeliveryStatus = willRetry ? MessageDeliveryStatus.Pending : MessageDeliveryStatus.Failed;
            message.DeliveryError = error.Length <= MaxErrorLength ? error : error[..MaxErrorLength];
            message.NextDeliveryAttemptAt = willRetry
                ? UtcNow + RetryDelays[message.DeliveryAttempts - 1]
                : null;
        }

        await db.SaveChangesAsync(CancellationToken.None);
    }

    public async Task RetryDueAsync(CancellationToken cancellationToken)
    {
        var now = UtcNow;
        var due = db.Messages.Where(x =>
            x.DeliveryStatus == MessageDeliveryStatus.Pending && x.NextDeliveryAttemptAt <= now);

        var ids = await due
            .OrderBy(x => x.NextDeliveryAttemptAt)
            .Select(x => x.Id)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        foreach (var id in ids)
        {
            cancellationToken.ThrowIfCancellationRequested();
            db.ChangeTracker.Clear();

            var message = await due
                .Include(x => x.Conversation).ThenInclude(x => x.SocialAccount)
                .Include(x => x.Conversation).ThenInclude(x => x.SocialIdentity)
                .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

            if (message is null || !await TryClaimAsync(message, cancellationToken))
            {
                continue;
            }

            await SendAsync(message.Conversation, message);

            logger.LogInformation(
                "Automatic delivery attempt {Attempt} for message {MessageId} ended as {Status}.",
                message.DeliveryAttempts,
                message.Id,
                message.DeliveryStatus);
        }
    }

    // A message that is Pending with no retry scheduled was being sent when the process stopped.
    // It may have been delivered, so a person decides whether to send it again.
    public async Task FailInterruptedAsync(CancellationToken cancellationToken)
    {
        var cutoff = UtcNow - InterruptedAfter;

        db.ChangeTracker.Clear();

        var interrupted = await db.Messages
            .Where(x => x.DeliveryStatus == MessageDeliveryStatus.Pending &&
                        x.NextDeliveryAttemptAt == null &&
                        (x.LastDeliveryAttemptAt ?? x.SentAt) < cutoff)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        if (interrupted.Count == 0)
        {
            return;
        }

        foreach (var message in interrupted)
        {
            message.DeliveryStatus = MessageDeliveryStatus.Failed;
            message.DeliveryError =
                "Sending was interrupted, so this reply may already have arrived. Check before retrying.";
        }

        // On a conflict nothing is saved, and the next run picks up whatever is still interrupted.
        if (await TrySaveAsync(cancellationToken))
        {
            logger.LogWarning("Marked {Count} interrupted deliveries as failed.", interrupted.Count);
        }
    }

    private async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);

            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }
}
