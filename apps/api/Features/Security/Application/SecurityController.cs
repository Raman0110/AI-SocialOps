using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SocialOps.Api.Shared.Auth;
using SocialOps.Api.Shared.Data;
using SocialOps.Api.Shared.Tenancy;

namespace SocialOps.Api.Features.Security.Application;

public sealed record SecurityEventResponse(
    long Sequence,
    DateTime OccurredAt,
    string EventType,
    string Summary,
    string? UserName,
    string? IpAddress);

[ApiController]
[Authorize(Policy = SocialOpsPolicies.TenantAdmin)]
[Route("api/security")]
public sealed class SecurityController(
    SocialOpsDbContext db,
    SecurityEventLog log,
    ITenantContext tenant) : ControllerBase
{
    [HttpGet("events")]
    public async Task<ActionResult<IReadOnlyList<SecurityEventResponse>>> GetEvents(CancellationToken cancellationToken)
    {
        var organizationId = tenant.RequireOrganizationId();
        var events =
            from entry in db.SecurityEvents.AsNoTracking()
            where entry.OrganizationId == organizationId
            join user in db.Users on entry.UserId equals (Guid?)user.Id into users
            from user in users.DefaultIfEmpty()
            orderby entry.Sequence descending
            select new SecurityEventResponse(
                entry.Sequence,
                entry.OccurredAt,
                entry.EventType,
                entry.Summary,
                user != null ? user.Name : null,
                entry.IpAddress);

        return Ok(await events.Take(100).ToListAsync(cancellationToken));
    }

    // Checks the whole chain, which spans every workspace, but reveals only whether it is intact.
    [HttpGet("events/verification")]
    public async Task<ActionResult<object>> Verify(CancellationToken cancellationToken)
    {
        var result = await log.VerifyAsync(cancellationToken);

        return Ok(new { result.Valid });
    }
}
