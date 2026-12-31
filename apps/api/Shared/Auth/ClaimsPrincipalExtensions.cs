using System.Security.Claims;

namespace SocialOps.Api.Shared.Auth;

public static class ClaimsPrincipalExtensions
{
    public static Guid RequireSessionId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(SocialOpsClaimTypes.SessionId), out var sessionId)
            ? sessionId
            : throw new UnauthorizedAccessException("A signed-in session is required.");
}
