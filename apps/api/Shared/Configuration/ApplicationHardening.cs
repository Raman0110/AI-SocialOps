using SocialOps.Api.Shared.Auth;

namespace SocialOps.Api.Shared.Configuration;

public static class ApplicationHardening
{
    // The credentials in appsettings.Development.json and docker-compose.yml are public in the
    // repository. Refuse to start with them anywhere else instead of running wide open.
    public static void RejectDevelopmentSecrets(this WebApplication app)
    {
        if (app.Environment.IsDevelopment())
        {
            return;
        }

        var settings = new[]
            {
                "Authentication:Jwt:SigningKey",
                SecurityKeys.MasterKeySetting,
                "Agent:ApiKey"
            }
            .Select(name => (Name: name, Value: app.Configuration[name]))
            .Concat(app.Configuration.GetSection("Authentication:ApiKey:Keys").GetChildren()
                .Select(key => (Name: key.Path, Value: key["Key"])));

        foreach (var (name, value) in settings)
        {
            if (value?.StartsWith("dev-", StringComparison.OrdinalIgnoreCase) == true ||
                value?.StartsWith("development-only", StringComparison.OrdinalIgnoreCase) == true)
            {
                throw new InvalidOperationException(
                    $"{name} still has its public development value. Set a random secret before running outside Development.");
            }
        }
    }

    // The API serves data, never pages, so browsers are told to treat it that way.
    public static void UseSecurityHeaders(this WebApplication app)
    {
        app.Use((context, next) =>
        {
            var headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "no-referrer";

            // Swagger UI, which needs scripts, exists only in Development.
            if (!context.Request.Path.StartsWithSegments("/swagger"))
            {
                headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
                headers.CacheControl = "no-store";
            }

            return next(context);
        });
    }
}
