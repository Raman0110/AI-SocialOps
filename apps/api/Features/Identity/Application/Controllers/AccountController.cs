using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SocialOps.Api.Features.Identity.Application.Dtos;
using SocialOps.Api.Features.Identity.Application.Services;
using SocialOps.Api.Shared.Auth;
using SocialOps.Api.Shared.Configuration;
using SocialOps.Api.Shared.Tenancy;

namespace SocialOps.Api.Features.Identity.Application.Controllers;

[ApiController]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
[Route("api/account")]
public sealed class AccountController(AccountService account, ITenantContext tenant) : ControllerBase
{
    [HttpGet("security")]
    public async Task<ActionResult<AccountSecurityResponse>> Get(CancellationToken cancellationToken) =>
        Ok(await account.GetAsync(Actor(), cancellationToken));

    [HttpPost("password")]
    [EnableRateLimiting(RateLimitPolicies.Credentials)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        await account.ChangePasswordAsync(Actor(), request, cancellationToken);

        return NoContent();
    }

    [HttpPost("mfa/setup")]
    [EnableRateLimiting(RateLimitPolicies.Credentials)]
    public async Task<ActionResult<MfaSetupResponse>> BeginMfaSetup(BeginMfaSetupRequest request, CancellationToken cancellationToken) =>
        Ok(await account.BeginMfaSetupAsync(Actor(), request.Password, cancellationToken));

    [HttpPost("mfa/enable")]
    [EnableRateLimiting(RateLimitPolicies.Credentials)]
    public async Task<ActionResult<RecoveryCodesResponse>> EnableMfa(EnableMfaRequest request, CancellationToken cancellationToken) =>
        Ok(await account.EnableMfaAsync(Actor(), request.Code, cancellationToken));

    [HttpPost("mfa/disable")]
    [EnableRateLimiting(RateLimitPolicies.Credentials)]
    public async Task<IActionResult> DisableMfa(DisableMfaRequest request, CancellationToken cancellationToken)
    {
        await account.DisableMfaAsync(Actor(), request, cancellationToken);

        return NoContent();
    }

    [HttpDelete("sessions/{sessionId:guid}")]
    public async Task<IActionResult> RevokeSession(Guid sessionId, CancellationToken cancellationToken)
    {
        await account.RevokeSessionAsync(Actor(), sessionId, cancellationToken);

        return NoContent();
    }

    private AccountActor Actor() => new(
        Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!),
        User.RequireSessionId(),
        tenant.RequireOrganizationId());
}
