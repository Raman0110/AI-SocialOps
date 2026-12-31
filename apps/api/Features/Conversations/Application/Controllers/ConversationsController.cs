using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SocialOps.Api.Features.Conversations.Application.Services.SuggestReplyService;
using SocialOps.Api.Features.Conversations.Application.Services.AnalyzeConversation;
using SocialOps.Api.Features.Conversations.Application.Dtos.SuggestReply;
using SocialOps.Api.Features.Conversations.Application.Dtos;
using SocialOps.Api.Features.Conversations.Application.Services;
using SocialOps.Api.Features.Conversations.Application.GenerateAgentReply;
using SocialOps.Api.Features.Conversations.Domain;
using SocialOps.Api.Features.SocialAccounts.Domain;
using SocialOps.Api.Shared.Auth;
using SocialOps.Api.Shared.Configuration;
using SocialOps.Api.Shared.Exceptions;
using SocialOps.Api.Shared.Tenancy;


namespace SocialOps.Api.Features.Conversations.Controllers;

[ApiController]
[Authorize(Policy = SocialOpsPolicies.TenantReader)]
[Route("api/conversations")]
public sealed class ConversationsController : ControllerBase
{
    private readonly ConversationsService _conversationService;
    private readonly MessageService _messageService;
    private readonly IValidator<CreateConversationRequest> _conversationValidator;
    private readonly IValidator<AddMessageRequest> _messageValidator;
    private readonly AnalyzeConversationService _analyzeService;
    private readonly SuggestReplyService _suggestReplyService;
    private readonly GenerateAgentReplyService _generateAgentReplyService;
    private readonly ConversationAssignmentService _assignmentService;
    private readonly InternalNoteService _internalNoteService;
    private readonly ConversationAuditService _auditService;
    private readonly ConversationStatusService _statusService;
    private readonly ITenantContext _tenantContext;

    public ConversationsController(
        ConversationsService createConversationService,
        MessageService messageService,
        IValidator<CreateConversationRequest> conversationValidator,
        IValidator<AddMessageRequest> messageValidator,
        AnalyzeConversationService analyzeService,
        SuggestReplyService suggestReplyService,
        GenerateAgentReplyService generateAgentReplyService,
        ConversationAssignmentService assignmentService,
        InternalNoteService internalNoteService,
        ConversationAuditService auditService,
        ConversationStatusService statusService,
        ITenantContext tenantContext
        )
    {
        _conversationService = createConversationService;
        _messageService = messageService;
        _conversationValidator = conversationValidator;
        _messageValidator = messageValidator;
        _analyzeService = analyzeService;
        _suggestReplyService = suggestReplyService;
        _generateAgentReplyService = generateAgentReplyService;
        _assignmentService = assignmentService;
        _internalNoteService = internalNoteService;
        _auditService = auditService;
        _statusService = statusService;
        _tenantContext = tenantContext;
    }

    [HttpPost]
    [Authorize(Policy = SocialOpsPolicies.TenantOperator)]
    public async Task<ActionResult<CreateConversationResponse>> Create([FromBody] CreateConversationRequest request, CancellationToken cancellationToken)
    {
        request = request with
        {
            OrganizationId = _tenantContext.RequireOrganizationId()
        };

        var validationResult = await _conversationValidator.ValidateAsync(request, cancellationToken);

        if (!validationResult.IsValid) return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));

        var response = await _conversationService.CreateAsync(request, cancellationToken);

        return CreatedAtAction(nameof(GetById), new { id = response.Id }, response);
    }

    [HttpPost("{conversationId:guid}/messages")]
    [Authorize(Policy = SocialOpsPolicies.TenantOperator)]
    public async Task<ActionResult<MessageResponse>> AddMessage(Guid conversationId, [FromBody] AddMessageRequest request, CancellationToken cancellationToken)
    {
        var conversation = await RequireConversationAccess(conversationId, cancellationToken);

        if (conversation is null) return NotFound();

        var validationResult = await _messageValidator.ValidateAsync(request, cancellationToken);

        if (!validationResult.IsValid)
        {
            return ValidationProblem(new ValidationProblemDetails(validationResult.ToDictionary()));
        }

        var response = await _messageService.AddAsync(conversationId, request, cancellationToken);

        return Ok(response);
    }

    [HttpPost("{conversationId:guid}/messages/{messageId:guid}/retry")]
    [Authorize(Policy = SocialOpsPolicies.TenantOperator)]
    public async Task<ActionResult<MessageResponse>> RetryMessage(
        Guid conversationId,
        Guid messageId,
        CancellationToken cancellationToken)
    {
        var conversation = await RequireConversationAccess(conversationId, cancellationToken);

        if (conversation is null) return NotFound();

        var response = await _messageService.RetryDeliveryAsync(conversationId, messageId, cancellationToken);

        return Ok(response);
    }

    [HttpGet]
    public async Task<ActionResult<InboxPageResponse>> GetInbox(
        [FromQuery] Guid? organizationId,
        [FromQuery] string? assignee,
        [FromQuery] string? search,
        [FromQuery] SocialPlatform? platform,
        [FromQuery] ConversationStatus? status,
        [FromQuery] ConversationPriority? priority,
        [FromQuery] string? tag,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = InboxQuery.DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        var tenantOrganizationId = _tenantContext.RequireOrganizationId();

        if (organizationId.HasValue)
        {
            _tenantContext.EnsureOrganization(organizationId.Value);
        }

        if (!AssigneeFilter.TryParse(assignee, CurrentMemberUserId(), out var assigneeFilter))
        {
            ModelState.AddModelError(
                nameof(assignee),
                "Use 'unassigned', a user id, or 'me' (signed-in users only).");

            return ValidationProblem(ModelState);
        }

        var query = new InboxQuery(search, platform, status, priority, tag, assigneeFilter, page, pageSize);
        var response = await _conversationService.GetAsync(tenantOrganizationId, query, cancellationToken);

        return Ok(response);
    }

    [HttpGet("summary")]
    public async Task<ActionResult<InboxSummaryResponse>> GetSummary(CancellationToken cancellationToken) =>
        Ok(await _conversationService.GetSummaryAsync(_tenantContext.RequireOrganizationId(), cancellationToken));

    [HttpGet("tags")]
    public async Task<ActionResult<IReadOnlyList<string>>> GetTags(CancellationToken cancellationToken) =>
        Ok(await _conversationService.GetTagsAsync(_tenantContext.RequireOrganizationId(), cancellationToken));

    [HttpGet("assignees")]
    public async Task<ActionResult<IReadOnlyList<AssignableMemberResponse>>> GetAssignees(CancellationToken cancellationToken)
    {
        var response = await _assignmentService.GetAssignableMembersAsync(
            _tenantContext.RequireOrganizationId(),
            cancellationToken);

        return Ok(response);
    }

    [HttpPut("{conversationId:guid}/assignee")]
    [Authorize(Policy = SocialOpsPolicies.TenantOperator)]
    public async Task<ActionResult<ConversationAssignmentResponse>> Assign(
        Guid conversationId,
        [FromBody] AssignConversationRequest request,
        CancellationToken cancellationToken)
    {
        var conversation = await RequireConversationAccess(conversationId, cancellationToken);

        if (conversation is null) return NotFound();

        var response = await _assignmentService.AssignAsync(
            conversation.OrganizationId,
            conversationId,
            request.UserId,
            RequireMemberUserId(),
            cancellationToken);

        return Ok(response);
    }

    [HttpDelete("{conversationId:guid}/assignee")]
    [Authorize(Policy = SocialOpsPolicies.TenantOperator)]
    public async Task<ActionResult<ConversationAssignmentResponse>> Unassign(
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var conversation = await RequireConversationAccess(conversationId, cancellationToken);

        if (conversation is null) return NotFound();

        var response = await _assignmentService.UnassignAsync(
            conversation.OrganizationId,
            conversationId,
            RequireMemberUserId(),
            cancellationToken);

        return Ok(response);
    }

    [HttpPatch("bulk/assignee")]
    [Authorize(Policy = SocialOpsPolicies.TenantOperator)]
    public async Task<ActionResult<BulkConversationUpdateResponse>> BulkAssign([FromBody] BulkAssignConversationsRequest request, CancellationToken cancellationToken)
    {
        return Ok(await _assignmentService.BulkAssignAsync(_tenantContext.RequireOrganizationId(), request.ConversationIds, request.UserId, RequireMemberUserId(), cancellationToken));
    }

    [HttpGet("{conversationId:guid}/notes")]
    public async Task<ActionResult<IReadOnlyList<InternalNoteResponse>>> GetInternalNotes(Guid conversationId, CancellationToken cancellationToken)
    {
        var conversation = await RequireConversationAccess(conversationId, cancellationToken);
        if (conversation is null) return NotFound();
        return Ok(await _internalNoteService.GetAsync(conversation.OrganizationId, conversationId, cancellationToken));
    }

    [HttpGet("{conversationId:guid}/activity")]
    public async Task<ActionResult<IReadOnlyList<ConversationAuditResponse>>> GetActivity(Guid conversationId, CancellationToken cancellationToken)
    {
        var conversation = await RequireConversationAccess(conversationId, cancellationToken);
        if (conversation is null) return NotFound();
        return Ok(await _auditService.GetAsync(conversation.OrganizationId, conversationId, cancellationToken));
    }

    [HttpPatch("{conversationId:guid}/status")]
    [Authorize(Policy = SocialOpsPolicies.TenantOperator)]
    public async Task<ActionResult<ConversationStatusResponse>> UpdateStatus(Guid conversationId, [FromBody] UpdateConversationStatusRequest request, CancellationToken cancellationToken)
    {
        var conversation = await RequireConversationAccess(conversationId, cancellationToken);
        if (conversation is null) return NotFound();
        var actorId = RequireMemberUserId();
        return Ok(await _statusService.UpdateAsync(conversation.OrganizationId, conversationId, actorId, request.Status, cancellationToken));
    }

    [HttpPatch("bulk/status")]
    [Authorize(Policy = SocialOpsPolicies.TenantOperator)]
    public async Task<ActionResult<BulkConversationUpdateResponse>> BulkUpdateStatus([FromBody] BulkUpdateConversationStatusRequest request, CancellationToken cancellationToken)
    {
        return Ok(await _statusService.BulkUpdateStatusAsync(_tenantContext.RequireOrganizationId(), request.ConversationIds, RequireMemberUserId(), request.Status, cancellationToken));
    }

    [HttpPatch("{conversationId:guid}/priority")]
    [Authorize(Policy = SocialOpsPolicies.TenantOperator)]
    public async Task<ActionResult<ConversationPriority>> UpdatePriority(Guid conversationId, [FromBody] UpdateConversationPriorityRequest request, CancellationToken cancellationToken)
    {
        var conversation = await RequireConversationAccess(conversationId, cancellationToken);
        if (conversation is null) return NotFound();
        var actorId = RequireMemberUserId();
        return Ok(await _statusService.UpdatePriorityAsync(conversation.OrganizationId, conversationId, actorId, request.Priority, cancellationToken));
    }

    [HttpPatch("bulk/priority")]
    [Authorize(Policy = SocialOpsPolicies.TenantOperator)]
    public async Task<ActionResult<BulkConversationUpdateResponse>> BulkUpdatePriority([FromBody] BulkUpdateConversationPriorityRequest request, CancellationToken cancellationToken)
    {
        return Ok(await _statusService.BulkUpdatePriorityAsync(_tenantContext.RequireOrganizationId(), request.ConversationIds, RequireMemberUserId(), request.Priority, cancellationToken));
    }

    [HttpPatch("bulk/tags")]
    [Authorize(Policy = SocialOpsPolicies.TenantOperator)]
    public async Task<ActionResult<BulkConversationUpdateResponse>> BulkUpdateTags([FromBody] BulkUpdateConversationTagsRequest request, CancellationToken cancellationToken)
    {
        return Ok(await _statusService.BulkUpdateTagsAsync(_tenantContext.RequireOrganizationId(), request.ConversationIds, RequireMemberUserId(), request.Tag, request.Operation, cancellationToken));
    }

    [HttpPatch("{conversationId:guid}/tags")]
    [Authorize(Policy = SocialOpsPolicies.TenantOperator)]
    public async Task<ActionResult<IReadOnlyList<string>>> UpdateTags(Guid conversationId, [FromBody] UpdateConversationTagsRequest request, CancellationToken cancellationToken)
    {
        var conversation = await RequireConversationAccess(conversationId, cancellationToken);
        if (conversation is null) return NotFound();
        var actorId = RequireMemberUserId();
        return Ok(await _statusService.UpdateTagsAsync(conversation.OrganizationId, conversationId, actorId, request.Tags, cancellationToken));
    }

    [HttpPost("{conversationId:guid}/notes")]
    [Authorize(Policy = SocialOpsPolicies.TenantOperator)]
    public async Task<ActionResult<InternalNoteResponse>> AddInternalNote(Guid conversationId, [FromBody] CreateInternalNoteRequest request, CancellationToken cancellationToken)
    {
        var conversation = await RequireConversationAccess(conversationId, cancellationToken);
        if (conversation is null) return NotFound();
        var authorId = RequireMemberUserId();
        var note = await _internalNoteService.AddAsync(conversation.OrganizationId, conversationId, authorId, request.Content, cancellationToken);
        return CreatedAtAction(nameof(GetInternalNotes), new { conversationId }, note);
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<GetConversationResponse>> GetById(Guid id, CancellationToken cancellationToken)
    {
        var response = await _conversationService.GetByIdAsync(id, cancellationToken);

        if (response is null) return NotFound();

        _tenantContext.EnsureOrganization(response.OrganizationId);

        return Ok(response);
    }

    [HttpPost("{conversationId:guid}/analyze")]
    [EnableRateLimiting(RateLimitPolicies.Ai)]
    [Authorize(Policy = SocialOpsPolicies.TenantOperator)]
    public async Task<ActionResult<AnalyzeConversationResponse>> Analyze(Guid conversationId, CancellationToken cancellationToken)
    {
        var conversation = await RequireConversationAccess(conversationId, cancellationToken);

        if (conversation is null) return NotFound();

        var response = await _analyzeService.AnalyzeAsync(conversationId, cancellationToken);

        if (response is null) return NotFound("No inbound message was found for this conversation.");

        return Ok(response);
    }

    [HttpPost("{conversationId:guid}/suggest-reply")]
    [EnableRateLimiting(RateLimitPolicies.Ai)]
    [Authorize(Policy = SocialOpsPolicies.TenantOperator)]
    public async Task<ActionResult<SuggestReplyResponse>> SuggestReply(Guid conversationId, CancellationToken cancellationToken)
    {
        var conversation = await RequireConversationAccess(conversationId, cancellationToken);

        if (conversation is null) return NotFound();

        var response = await _suggestReplyService.GenerateAsync(conversationId, cancellationToken);

        if (response is null) return NotFound("Conversation or conversation messages were not found.");

        return Ok(response);
    }

    [HttpPost(
    "{conversationId:guid}/agent-reply")]
    [EnableRateLimiting(RateLimitPolicies.Ai)]
    [Authorize(Policy = SocialOpsPolicies.TenantOperator)]
    public async Task<ActionResult<GenerateAgentReplyResponse>> GenerateAgentReply(Guid conversationId, CancellationToken cancellationToken)
    {
        var conversation = await RequireConversationAccess(conversationId, cancellationToken);

        if (conversation is null) return NotFound();

        var response = await _generateAgentReplyService.GenerateAsync(conversationId, cancellationToken);

        if (response is null) return NotFound("Conversation or inbound message was not found.");

        return Ok(response);
    }

    // Only user sessions carry a membership; API keys are machines and have no "me".
    private Guid? CurrentMemberUserId() =>
        User.HasClaim(claim => claim.Type == SocialOpsClaimTypes.MembershipId) &&
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            ? userId
            : null;

    // Changes are audited against a person, so machine credentials cannot make them.
    private Guid RequireMemberUserId() =>
        CurrentMemberUserId()
            ?? throw new TenantAccessDeniedException("Only a signed-in member can make this change.");

    private async Task<GetConversationResponse?> RequireConversationAccess(
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        var conversation = await _conversationService.GetByIdAsync(conversationId, cancellationToken);

        if (conversation is null)
        {
            return null;
        }

        _tenantContext.EnsureOrganization(conversation.OrganizationId);

        return conversation;
    }
}
