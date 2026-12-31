using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SocialOps.Api.Features.AgentActions.Application.Abstractions;
using SocialOps.Api.Features.AgentActions.Application.CreateTicketProposal;
using SocialOps.Api.Features.Security.Application;
using SocialOps.Api.Features.Tickets.Domain;
using SocialOps.Api.Shared.Data;

namespace SocialOps.Api.Features.AgentActions.Application.Services.ApproveAgentAction;

public sealed class AgentActionService
{
  private readonly IAgentActionRepository _actionRepository;
  private readonly SocialOpsDbContext _dbContext;
  private readonly SecurityEventLog _securityLog;

  public AgentActionService(
    IAgentActionRepository actionRepository,
    SocialOpsDbContext dbContext,
    SecurityEventLog securityLog)
  {
    _actionRepository = actionRepository;
    _dbContext = dbContext;
    _securityLog = securityLog;
  }

  public async Task<Guid?> ApproveAsync(
    Guid actionId,
    Guid organizationId,
    Guid reviewerId,
    CancellationToken cancellationToken = default)
  {
    var action = await _actionRepository.GetByIdAsync(actionId, cancellationToken);

    if (action is null ||
        action.OrganizationId != organizationId ||
        action.Status != AgentActionStatus.Pending)
    {
      return null;
    }

    if (action.Type != AgentActionType.CreateSupportTicket) throw new InvalidOperationException($"Unsupported action type: {action.Type}");

    var payload = JsonSerializer.Deserialize<CreateTicketProposalPayload>(action.PayloadJson);

    if (payload is null) throw new InvalidOperationException("Invalid agent action payload.");

    var ticket = new SupportTicket
    {
      Id = Guid.NewGuid(),
      OrganizationId = action.OrganizationId,
      ConversationId = action.ConversationId,
      Title = payload.Title,
      Description = payload.Description,
      Priority = payload.Priority,
      Status = TicketStatus.Open
    };

    _dbContext.SupportTickets.Add(ticket);

    action.Status = AgentActionStatus.Approved;
    action.ReviewedAt = DateTime.UtcNow;

    if (!await TrySaveReviewAsync(cancellationToken)) return null;

    await _securityLog.RecordAsync(
        SecurityEventTypes.AiActionApproved, organizationId, reviewerId,
        $"Approved AI action {action.Id}, which created ticket {ticket.Id}.");

    return ticket.Id;
  }

  public async Task<bool> RejectAsync(
    Guid actionId,
    Guid organizationId,
    Guid reviewerId,
    CancellationToken cancellationToken = default)
  {
    var action = await _actionRepository.GetByIdAsync(actionId, cancellationToken);

    if (action is null ||
        action.OrganizationId != organizationId ||
        action.Status != AgentActionStatus.Pending)
    {
      return false;
    }

    action.Status = AgentActionStatus.Rejected;

    action.ReviewedAt = DateTime.UtcNow;

    if (!await TrySaveReviewAsync(cancellationToken)) return false;

    await _securityLog.RecordAsync(
        SecurityEventTypes.AiActionRejected, organizationId, reviewerId, $"Rejected AI action {action.Id}.");

    return true;
  }

  // The status is a concurrency token, so when two people review at once only the first counts
  // and an action never runs twice.
  private async Task<bool> TrySaveReviewAsync(CancellationToken cancellationToken)
  {
    try
    {
      await _dbContext.SaveChangesAsync(cancellationToken);

      return true;
    }
    catch (DbUpdateConcurrencyException)
    {
      return false;
    }
  }
}
