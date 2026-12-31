using SocialOps.Api.Features.AgentRuns.Application.Abstractions;
using SocialOps.Api.Features.AgentRuns.Domain;
using SocialOps.Api.Features.AI.Application.RunAgent.Dtos;
using SocialOps.Api.Features.AI.Infrastructure;
using SocialOps.Api.Features.Conversations.Application.Abstractions;
using SocialOps.Api.Features.Conversations.Application.Dtos;
using SocialOps.Api.Features.Security.Application;

namespace SocialOps.Api.Features.Conversations.Application.GenerateAgentReply;

public sealed class GenerateAgentReplyService
{
  private readonly IConversationRepository _conversationRepository;
  private readonly IMessageRepository _messageRepository;
  private readonly AgentClient _agentClient;
  private readonly IAgentRunRepository _agentRunRepository;
  private readonly SecurityEventLog _securityLog;

  public GenerateAgentReplyService(
      IConversationRepository conversationRepository,
      IMessageRepository messageRepository,
      AgentClient agentClient,
      IAgentRunRepository agentRunRepository,
      SecurityEventLog securityLog)
  {
    _conversationRepository = conversationRepository;
    _messageRepository = messageRepository;
    _agentClient = agentClient;
    _agentRunRepository = agentRunRepository;
    _securityLog = securityLog;
  }

  public async Task<GenerateAgentReplyResponse?> GenerateAsync(Guid conversationId, CancellationToken cancellationToken = default)
  {
    var conversation = await _conversationRepository.GetByIdAsync(conversationId, cancellationToken);

    if (conversation is null) return null;

    var latestMessage = await _messageRepository.GetLatestInboundAsync(conversationId, cancellationToken);

    if (latestMessage is null) return null;

    var agentRun = new AgentRun
    {
      Id = Guid.NewGuid(),
      OrganizationId = conversation.OrganizationId,
      ConversationId = conversation.Id,
      InputMessageId = latestMessage.Id,
      Status = AgentRunStatus.Running,
      StartedAt = DateTime.UtcNow
    };

    await _agentRunRepository.AddAsync(agentRun, cancellationToken);

    await _agentRunRepository.SaveChangesAsync(cancellationToken);

    RunAgentResponse result;

    try
    {
      result = await _agentClient.RunAgentAsync(new RunAgentRequest(conversationId.ToString(), latestMessage.Content), cancellationToken);
    }
    catch (Exception ex)
    {
      agentRun.Status = AgentRunStatus.Failed;

      agentRun.Error = ex.Message;

      agentRun.CompletedAt = DateTime.UtcNow;

      await _agentRunRepository.SaveChangesAsync(cancellationToken);

      throw;
    }

    agentRun.Model = result.Model;
    agentRun.Status = AgentRunStatus.Completed;
    agentRun.FinalReply = result.Reply;
    agentRun.CompletedAt = DateTime.UtcNow;

    foreach (var execution in result.ToolExecutions)
    {
      await _agentRunRepository.AddToolExecutionAsync(
          new AgentToolExecution
          {
            Id = Guid.NewGuid(),
            AgentRunId = agentRun.Id,
            ToolName = execution.ToolName,
            ArgumentsJson = execution.ArgumentsJson,
            ResultJson = execution.ResultJson,
            Success = execution.Success,
            Error = execution.Error,
            StartedAt = execution.StartedAt,
            CompletedAt = execution.CompletedAt
          },
          cancellationToken);
    }

    await _agentRunRepository.SaveChangesAsync(cancellationToken);

    var safetyFlags = result.SafetyFlags ?? [];

    if (safetyFlags.Count > 0)
    {
      await _securityLog.RecordAsync(
          SecurityEventTypes.AiReplyFlagged,
          conversation.OrganizationId,
          userId: null,
          $"AI run {agentRun.Id} was flagged: {string.Join(", ", safetyFlags)}.");
    }

    return new GenerateAgentReplyResponse(
        result.Reply,
        result.ToolsUsed,
        result.PendingActionIds,
        safetyFlags);
  }
}
