using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SocialOps.Api.Features.Conversations.Application.Dtos;
using SocialOps.Api.Features.Tickets.Application.Dtos;
using SocialOps.Api.Features.Tickets.Application.Services;
using SocialOps.Api.Features.Tickets.Domain;
using SocialOps.Api.Shared.Auth;
using SocialOps.Api.Shared.Tenancy;

namespace SocialOps.Api.Features.Tickets.Controllers;

[ApiController]
[Authorize(Policy = SocialOpsPolicies.TenantReader)]
[Route("api/tickets")]
public sealed class TicketsController(TicketService tickets, ITenantContext tenant) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<TicketPageResponse>> Get(
        [FromQuery] TicketStatus? status,
        [FromQuery] string? assignee,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        if (!AssigneeFilter.TryParse(assignee, CurrentMemberUserId(), out var assigneeFilter))
        {
            ModelState.AddModelError(nameof(assignee), "Use 'unassigned', a user id, or 'me' (signed-in users only).");
            return ValidationProblem(ModelState);
        }

        return Ok(await tickets.GetAsync(
            tenant.RequireOrganizationId(), status, assigneeFilter, page, pageSize, cancellationToken));
    }

    [HttpPatch("{ticketId:guid}/status")]
    [Authorize(Policy = SocialOpsPolicies.TenantOperator)]
    public async Task<ActionResult<TicketResponse>> UpdateStatus(
        Guid ticketId,
        [FromBody] UpdateTicketStatusRequest request,
        CancellationToken cancellationToken)
    {
        // Changes are audited against a person, so machine credentials cannot make them.
        if (CurrentMemberUserId() is not { } actorId) return Forbid();

        return Ok(await tickets.UpdateStatusAsync(
            tenant.RequireOrganizationId(), ticketId, actorId, request.Status, cancellationToken));
    }

    [HttpPut("{ticketId:guid}/assignee")]
    [Authorize(Policy = SocialOpsPolicies.TenantOperator)]
    public async Task<ActionResult<TicketResponse>> Assign(
        Guid ticketId,
        [FromBody] AssignTicketRequest request,
        CancellationToken cancellationToken)
    {
        if (CurrentMemberUserId() is not { } actorId) return Forbid();

        return Ok(await tickets.AssignAsync(
            tenant.RequireOrganizationId(), ticketId, actorId, request.UserId, cancellationToken));
    }

    private Guid? CurrentMemberUserId() =>
        User.HasClaim(claim => claim.Type == SocialOpsClaimTypes.MembershipId) &&
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            ? userId
            : null;
}
