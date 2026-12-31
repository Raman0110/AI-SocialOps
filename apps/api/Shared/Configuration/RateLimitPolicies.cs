using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using SocialOps.Api.Shared.Auth;

namespace SocialOps.Api.Shared.Configuration;

public static class RateLimitPolicies
{
    // Slows guessing across many accounts from one address; the account lockout covers many
    // addresses guessing at one account.
    public const string Credentials = "credentials";
    public const string Refresh = "refresh";

    // Every AI call costs money, so one workspace cannot run up an unlimited bill.
    public const string Ai = "ai";

    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var credentials = configuration.GetValue("RateLimiting:CredentialsPerMinute", 10);
        var refresh = configuration.GetValue("RateLimiting:RefreshPerMinute", 60);
        var ai = configuration.GetValue("RateLimiting:AiPerMinute", 30);

        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        Math.Ceiling(retryAfter.TotalSeconds).ToString("0");
                }

                return ValueTask.CompletedTask;
            };
            options.AddPolicy(Credentials, context => PerMinute(ClientAddress(context), credentials));
            options.AddPolicy(Refresh, context => PerMinute(ClientAddress(context), refresh));
            options.AddPolicy(Ai, context => PerMinute(
                context.User.FindFirstValue(SocialOpsClaimTypes.OrganizationId) ?? ClientAddress(context), ai));
        });
    }

    private static string ClientAddress(HttpContext context) =>
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    private static RateLimitPartition<string> PerMinute(string key, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permits,
            Window = TimeSpan.FromMinutes(1)
        });
}
