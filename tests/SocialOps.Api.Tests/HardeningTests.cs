using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Authorization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using SocialOps.Api.Shared.Auth;

namespace SocialOps.Api.Tests;

public sealed class HardeningTests
{
    // Test vectors from RFC 6238, appendix B (SHA-1), shortened to six digits.
    [Theory]
    [InlineData(59, "287082")]
    [InlineData(1111111109, "081804")]
    [InlineData(1111111111, "050471")]
    [InlineData(1234567890, "005924")]
    [InlineData(2000000000, "279037")]
    [InlineData(20000000000, "353130")]
    public void Totp_matches_the_rfc_6238_test_vectors(long unixSeconds, string expected)
    {
        var secret = Encoding.ASCII.GetBytes("12345678901234567890");

        Assert.Equal(expected, Totp.Compute(secret, Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(unixSeconds))));
    }

    [Fact]
    public void Base32_matches_the_rfc_4648_test_vector() =>
        Assert.Equal("MZXW6YTBOI", Totp.ToBase32(Encoding.ASCII.GetBytes("foobar")));

    [Fact]
    public void Mfa_secret_copied_to_another_user_or_altered_does_not_decrypt()
    {
        var protector = new MfaSecretProtector(new SecurityKeys(new ConfigurationBuilder()
            .AddInMemoryCollection([new(SecurityKeys.MasterKeySetting, new string('k', 32))])
            .Build()));
        var owner = Guid.NewGuid();
        var secret = Totp.GenerateSecret();
        var value = protector.Protect(owner, secret);
        var altered = Convert.FromBase64String(value);
        altered[^1] ^= 1;

        Assert.Equal(secret, protector.Unprotect(owner, value));
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(Guid.NewGuid(), value));
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(owner, Convert.ToBase64String(altered)));
    }

    [Fact]
    public async Task Sign_in_attempts_from_one_address_are_limited()
    {
        using var factory = new ApiFactory { CredentialsPerMinute = 3 };
        using var client = await factory.CreateClientWithKeyAsync(null);
        var statuses = new List<HttpStatusCode>();

        for (var i = 0; i < 4; i++)
        {
            // A different account each time, which the per-account lockout would not notice.
            var response = await client.PostAsJsonAsync("/api/auth/login", new { email = $"user{i}@example.com", password = "x" });
            statuses.Add(response.StatusCode);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, statuses[2]);
        Assert.Equal(HttpStatusCode.TooManyRequests, statuses[3]);
    }

    [Fact]
    public async Task Ai_requests_are_limited_per_workspace()
    {
        using var factory = new ApiFactory { AiPerMinute = 1 };
        using var a = await factory.CreateClientWithKeyAsync(ApiFactory.KeyA);
        using var b = await factory.CreateClientWithKeyAsync(ApiFactory.KeyB);
        // Unknown conversations, so the limit is what is tested and no model is called.
        string Url() => $"/api/conversations/{Guid.NewGuid()}/analyze";

        var first = await a.PostAsync(Url(), null);
        var second = await a.PostAsync(Url(), null);
        var otherWorkspace = await b.PostAsync(Url(), null);

        Assert.NotEqual(HttpStatusCode.TooManyRequests, first.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
        Assert.NotEqual(HttpStatusCode.TooManyRequests, otherWorkspace.StatusCode);
    }

    [Fact]
    public void Every_endpoint_requires_authorization_except_the_listed_ones()
    {
        using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        var open = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(x => x.Metadata.GetMetadata<IAllowAnonymous>() is not null ||
                        x.Metadata.GetMetadata<IAuthorizeData>() is null)
            .Select(x => x.RoutePattern.RawText!.TrimStart('/').ToLowerInvariant())
            .Distinct()
            .Order()
            .ToArray();

        // Adding to this list is a decision to expose something to the internet.
        Assert.Equal(
        [
            "api/auth/login",
            "api/auth/logout",
            "api/auth/refresh",
            "api/webhooks/instagram",
            "api/webhooks/instagram/sandbox"
        ], open);
    }

    [Fact]
    public async Task Responses_carry_security_headers_and_api_docs_are_not_public()
    {
        using var factory = new ApiFactory();
        using var client = await factory.CreateClientWithKeyAsync(ApiFactory.KeyA);

        var response = await client.GetAsync("/api/conversations");
        var docs = await client.GetAsync("/swagger/v1/swagger.json");

        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Contains("default-src 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.Equal(HttpStatusCode.NotFound, docs.StatusCode);
    }

    [Fact]
    public async Task Refresh_cookie_is_secure_even_when_a_proxy_talks_plain_http_to_the_api()
    {
        using var factory = new ApiFactory();
        (await factory.CreateClientWithKeyAsync(null)).Dispose();
        using var client = factory.CreateClient();
        Assert.Equal("http", client.BaseAddress!.Scheme);

        var response = await client.PostAsJsonAsync("/api/auth/login",
            new { email = ApiFactory.UserEmail, password = ApiFactory.UserPassword, organizationId = ApiFactory.OrgA });

        Assert.Contains("; secure", response.Headers.GetValues("Set-Cookie").Single(), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("Authentication:Jwt:SigningKey", "development-only-socialops-signing-key-change-in-production")]
    [InlineData("Security:MasterKey", "development-only-socialops-master-key-change-in-production")]
    [InlineData("Agent:ApiKey", "dev-agent-service-key")]
    [InlineData("Authentication:ApiKey:Keys:0:Key", "dev-agent-key")]
    public void Public_development_secrets_stop_the_api_from_starting_elsewhere(string setting, string value)
    {
        using var factory = new ApiFactory();
        using var misconfigured = factory.WithWebHostBuilder(builder => builder.UseSetting(setting, value));

        var error = Assert.ThrowsAny<Exception>(() => misconfigured.CreateClient());

        Assert.Contains("public development value", error.ToString());
    }
}
