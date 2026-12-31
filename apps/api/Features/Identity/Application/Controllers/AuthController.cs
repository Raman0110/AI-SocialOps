using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SocialOps.Api.Features.Identity.Application.Dtos;
using SocialOps.Api.Features.Identity.Application.Services;
using SocialOps.Api.Shared.Auth;
using SocialOps.Api.Shared.Configuration;
using SocialOps.Api.Shared.Tenancy;

namespace SocialOps.Api.Features.Identity.Application.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    private const string RefreshCookie = "socialops_refresh";

    private readonly AuthService _authService;
    private readonly ITenantContext _tenantContext;
    private readonly IWebHostEnvironment _environment;

    public AuthController(AuthService authService, ITenantContext tenantContext, IWebHostEnvironment environment)
    {
        _authService = authService;
        _tenantContext = tenantContext;
        _environment = environment;
    }

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Credentials)]
    [HttpPost("login")]
    public async Task<ActionResult<AuthSessionResponse>> Login(
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["credentials"] = ["Email and password are required."]
            }));
        }

        var result = await _authService.LoginAsync(request, cancellationToken);

        return result.Outcome switch
        {
            LoginOutcome.Success => SessionStarted(result),
            LoginOutcome.CodeRequired => LoginProblem("mfa_required", "Enter the code from your authenticator app."),
            LoginOutcome.CodeInvalid => LoginProblem("mfa_invalid", "The code is incorrect or was already used."),
            _ => LoginProblem("invalid_credentials", "The email or password is incorrect.")
        };
    }

    // The refresh token travels only in an HttpOnly cookie, so scripts on the page, including
    // injected ones, can never read it. SameSite=Strict keeps other sites from using it.
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Refresh)]
    [HttpPost("refresh")]
    public async Task<ActionResult<AuthSessionResponse>> Refresh(
        [FromQuery] Guid? organizationId,
        CancellationToken cancellationToken)
    {
        if (Request.Cookies[RefreshCookie] is not { Length: > 0 } refreshToken) return Unauthorized();

        var result = await _authService.RefreshAsync(refreshToken, organizationId, cancellationToken);

        if (result.Outcome == LoginOutcome.Success) return SessionStarted(result);

        Response.Cookies.Delete(RefreshCookie, CookieOptions());

        return Unauthorized();
    }

    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Refresh)]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        if (Request.Cookies[RefreshCookie] is { Length: > 0 } refreshToken)
        {
            await _authService.LogoutAsync(refreshToken, cancellationToken);
        }

        Response.Cookies.Delete(RefreshCookie, CookieOptions());

        return NoContent();
    }

    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
    [HttpGet("me")]
    public async Task<ActionResult<CurrentSessionResponse>> Me(CancellationToken cancellationToken)
    {
        var response = await _authService.GetCurrentAsync(
            RequireUserId(),
            _tenantContext.RequireOrganizationId(),
            cancellationToken);

        return response is null ? Unauthorized() : Ok(response);
    }

    [Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
    [HttpPost("switch-organization")]
    public async Task<ActionResult<AuthSessionResponse>> SwitchOrganization(
        SwitchOrganizationRequest request,
        CancellationToken cancellationToken)
    {
        var response = await _authService.SwitchOrganizationAsync(
            RequireUserId(),
            User.RequireSessionId(),
            request.OrganizationId,
            cancellationToken);

        return response is null ? Forbid() : Ok(response);
    }

    private ActionResult<AuthSessionResponse> SessionStarted(LoginResult result)
    {
        if (result.RefreshToken is { } token)
        {
            var options = CookieOptions();
            options.Expires = token.ExpiresAt;
            Response.Cookies.Append(RefreshCookie, token.Value, options);
        }

        return Ok(result.Response);
    }

    private CookieOptions CookieOptions() => new()
    {
        HttpOnly = true,
        Secure = Request.IsHttps || !_environment.IsDevelopment(),
        SameSite = SameSiteMode.Strict,
        Path = "/api/auth"
    };

    private ObjectResult LoginProblem(string code, string detail) =>
        Problem(
            statusCode: StatusCodes.Status401Unauthorized,
            title: "Sign-in failed",
            detail: detail,
            extensions: new Dictionary<string, object?> { ["code"] = code });

    private Guid RequireUserId()
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier);

        return Guid.TryParse(value, out var userId)
            ? userId
            : throw new UnauthorizedAccessException("A user identity is required.");
    }
}
