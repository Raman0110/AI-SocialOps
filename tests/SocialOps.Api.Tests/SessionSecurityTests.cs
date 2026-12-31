using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SocialOps.Api.Features.Identity.Application.Dtos;
using SocialOps.Api.Features.Identity.Application.Services;
using SocialOps.Api.Features.Security.Application;
using SocialOps.Api.Shared.Auth;
using SocialOps.Api.Shared.Data;

namespace SocialOps.Api.Tests;

// Each test plays an attack against sign-in or sessions. A factory per test: lockouts and
// sessions are shared state.
public sealed class SessionSecurityTests : IDisposable
{
    private readonly ApiFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Guessing_locks_the_account_even_for_the_right_password_until_the_lockout_ends()
    {
        using var client = await CreateClientAsync();

        for (var i = 0; i < CredentialService.MaxAttempts; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, password: $"guess-{i}")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client)).StatusCode);

        _factory.Clock.Advance(CredentialService.LockoutDuration + TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client)).StatusCode);
        Assert.Contains(SecurityEventTypes.AccountLocked, await EventTypesAsync());
    }

    [Fact]
    public async Task Parallel_guesses_cannot_get_more_attempts_than_the_limit()
    {
        using var client = await CreateClientAsync();

        await Task.WhenAll(Enumerable.Range(0, 20).Select(i => LoginAsync(client, password: $"guess-{i}")));

        var checkedGuesses = (await EventTypesAsync()).Count(x => x == SecurityEventTypes.LoginFailed);
        Assert.InRange(checkedGuesses, 1, CredentialService.MaxAttempts);
    }

    [Fact]
    public async Task Unknown_email_wrong_password_and_locked_account_get_the_same_answer()
    {
        using var client = await CreateClientAsync();

        var unknown = await ProblemAsync(await LoginAsync(client, email: "nobody@example.com"));
        var wrong = await ProblemAsync(await LoginAsync(client, password: "wrong"));

        for (var i = 0; i < CredentialService.MaxAttempts; i++)
        {
            await LoginAsync(client, password: "wrong");
        }

        var locked = await ProblemAsync(await LoginAsync(client));

        Assert.Equal(unknown, wrong);
        Assert.Equal(unknown, locked);
    }

    [Fact]
    public async Task Refresh_token_is_only_in_a_protected_cookie_and_only_its_hash_is_stored()
    {
        using var client = await CreateClientAsync();

        var response = await LoginAsync(client);

        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/auth", cookie, StringComparison.OrdinalIgnoreCase);
        var token = RefreshToken(response);
        Assert.DoesNotContain(token, await response.Content.ReadAsStringAsync());
        await WithDbAsync(async db =>
            Assert.NotEqual(token, (await db.UserSessions.SingleAsync()).TokenHash));
    }

    [Fact]
    public async Task Stolen_refresh_token_used_after_the_owner_ends_the_whole_session()
    {
        using var client = await CreateClientAsync();
        var stolen = RefreshToken(await LoginAsync(client));
        var refreshed = await RefreshAsync(client, stolen);
        var ownerToken = RefreshToken(refreshed);
        var ownerAccess = await AccessTokenAsync(refreshed);
        Assert.Equal(HttpStatusCode.OK, (await GetInboxAsync(client, ownerAccess)).StatusCode);

        _factory.Clock.Advance(TimeSpan.FromMinutes(1));
        var theft = await RefreshAsync(client, stolen);

        Assert.Equal(HttpStatusCode.Unauthorized, theft.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(client, ownerToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetInboxAsync(client, ownerAccess)).StatusCode);
        Assert.Contains(SecurityEventTypes.RefreshTokenReused, await EventTypesAsync());
    }

    [Fact]
    public async Task Two_tabs_refreshing_at_once_stay_signed_in_without_a_second_token()
    {
        using var client = await CreateClientAsync();
        var token = RefreshToken(await LoginAsync(client));

        var first = await RefreshAsync(client, token);
        var second = await RefreshAsync(client, token);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.False(second.Headers.Contains("Set-Cookie"));
        Assert.Equal(HttpStatusCode.OK, (await RefreshAsync(client, RefreshToken(first))).StatusCode);
    }

    [Fact]
    public async Task Each_tab_stays_in_its_own_workspace_and_cannot_refresh_into_a_foreign_one()
    {
        using var client = await CreateClientAsync();
        var login = await LoginAsync(client);
        var switched = await PostAsync(client, await AccessTokenAsync(login), "/api/auth/switch-organization",
            new { organizationId = ApiFactory.OrgB });
        switched.EnsureSuccessStatusCode();

        var otherTab = await SendWithCookieAsync(
            client, $"/api/auth/refresh?organizationId={ApiFactory.OrgA}", RefreshToken(login));
        var session = await otherTab.Content.ReadFromJsonAsync<AuthSessionResponse>();
        var foreign = await SendWithCookieAsync(
            client, $"/api/auth/refresh?organizationId={Guid.NewGuid()}", RefreshToken(otherTab));

        Assert.Equal(ApiFactory.OrgA, session!.Organization.Id);
        Assert.Equal(HttpStatusCode.Unauthorized, foreign.StatusCode);
    }

    [Fact]
    public async Task Signing_in_upgrades_an_older_password_hash()
    {
        using var client = await CreateClientAsync();

        (await LoginAsync(client)).EnsureSuccessStatusCode();

        await WithDbAsync(async db =>
        {
            var hash = Convert.FromBase64String((await db.Users.SingleAsync(x => x.Id == ApiFactory.UserId)).PasswordHash);
            // ASP.NET Identity v3 format: version, PRF (2 = HMAC-SHA512), iterations.
            Assert.Equal(2u, BinaryPrimitives.ReadUInt32BigEndian(hash.AsSpan(1)));
            Assert.Equal(210_000u, BinaryPrimitives.ReadUInt32BigEndian(hash.AsSpan(5)));
        });
        (await LoginAsync(client)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Signing_out_stops_the_access_token_immediately()
    {
        using var client = await CreateClientAsync();
        var login = await LoginAsync(client);
        var access = await AccessTokenAsync(login);

        var logout = await SendWithCookieAsync(client, "/api/auth/logout", RefreshToken(login));

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetInboxAsync(client, access)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(client, RefreshToken(login))).StatusCode);
    }

    [Fact]
    public async Task Session_ends_when_idle_and_after_its_maximum_age()
    {
        using var client = await CreateClientAsync();
        var idle = RefreshToken(await LoginAsync(client));
        _factory.Clock.Advance(TimeSpan.FromHours(25));
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(client, idle)).StatusCode);

        var active = RefreshToken(await LoginAsync(client));
        for (var i = 0; i < 8; i++)
        {
            _factory.Clock.Advance(TimeSpan.FromHours(20));
            active = RefreshToken(await RefreshAsync(client, active));
        }

        _factory.Clock.Advance(TimeSpan.FromHours(20));
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(client, active)).StatusCode);
    }

    [Fact]
    public async Task Password_alone_is_not_enough_with_mfa_and_a_code_works_only_once()
    {
        using var client = await CreateClientAsync();
        var (secret, _) = await EnableMfaAsync(client);
        _factory.Clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal("mfa_required", await CodeAsync(await LoginAsync(client)));
        Assert.Equal("mfa_invalid", await CodeAsync(await LoginAsync(client, code: "000000x")));

        var code = CurrentCode(secret);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, code: code)).StatusCode);
        Assert.Equal("mfa_invalid", await CodeAsync(await LoginAsync(client, code: code)));
    }

    [Fact]
    public async Task Guessing_mfa_codes_locks_the_account()
    {
        using var client = await CreateClientAsync();
        var (secret, _) = await EnableMfaAsync(client);
        _factory.Clock.Advance(TimeSpan.FromMinutes(1));

        for (var i = 0; i < CredentialService.MaxAttempts; i++)
        {
            await LoginAsync(client, code: "guess");
            // Asking for the code prompt again must not reset the count.
            await LoginAsync(client);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, code: CurrentCode(secret))).StatusCode);
    }

    [Fact]
    public async Task Recovery_code_works_once_and_secrets_are_not_stored_in_the_clear()
    {
        using var client = await CreateClientAsync();
        var (secret, recoveryCodes) = await EnableMfaAsync(client);
        _factory.Clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, recoveryCode: recoveryCodes[0])).StatusCode);
        Assert.Equal("mfa_invalid", await CodeAsync(await LoginAsync(client, recoveryCode: recoveryCodes[0])));
        await WithDbAsync(async db =>
        {
            var user = await db.Users.SingleAsync(x => x.Id == ApiFactory.UserId);
            Assert.DoesNotContain(secret, user.TotpSecret);
            Assert.DoesNotContain(recoveryCodes[1], user.RecoveryCodeHashes);
            Assert.Equal(9, user.RecoveryCodeHashes.Count);
        });
    }

    [Fact]
    public async Task Hijacked_session_cannot_change_credentials_without_the_password()
    {
        using var client = await CreateClientAsync();
        var access = await AccessTokenAsync(await LoginAsync(client));

        var password = await PostAsync(client, access, "/api/account/password",
            new { currentPassword = "guess", newPassword = "a-brand-new-password" });
        var mfa = await PostAsync(client, access, "/api/account/mfa/setup", new { password = "guess" });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, password.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, mfa.StatusCode);
    }

    [Fact]
    public async Task Changing_the_password_ends_every_other_session()
    {
        using var client = await CreateClientAsync();
        var attacker = await AccessTokenAsync(await LoginAsync(client));
        var owner = await AccessTokenAsync(await LoginAsync(client));

        var changed = await PostAsync(client, owner, "/api/account/password",
            new { currentPassword = ApiFactory.UserPassword, newPassword = "a-brand-new-password" });

        Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetInboxAsync(client, attacker)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetInboxAsync(client, owner)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, password: "a-brand-new-password")).StatusCode);
    }

    [Fact]
    public async Task Sessions_of_other_users_can_be_neither_seen_nor_ended()
    {
        await _factory.AddMemberAsync(ApiFactory.OrgA, "agent@example.com", Features.Identity.Domain.MembershipRole.Agent);
        using var client = await CreateClientAsync();
        await LoginAsync(client);
        var agent = await AccessTokenAsync(await LoginAsync(client, email: "agent@example.com"));
        var ownerSession = Guid.Empty;
        await WithDbAsync(async db =>
            ownerSession = (await db.UserSessions.SingleAsync(x => x.UserId == ApiFactory.UserId)).Id);

        var list = await SendAsync(client, HttpMethod.Get, agent, "/api/account/security");
        var security = await list.Content.ReadFromJsonAsync<AccountSecurityResponse>();
        var end = await SendAsync(client, HttpMethod.Delete, agent, $"/api/account/sessions/{ownerSession}");

        Assert.True(Assert.Single(security!.Sessions).IsCurrent);
        Assert.Equal(HttpStatusCode.NotFound, end.StatusCode);
    }

    private async Task<HttpClient> CreateClientAsync()
    {
        (await _factory.CreateClientWithKeyAsync(null)).Dispose();

        // HTTPS because the cookie is Secure; cookies by hand because the tests replay old ones.
        return _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false
        });
    }

    private static Task<HttpResponseMessage> LoginAsync(
        HttpClient client,
        string email = ApiFactory.UserEmail,
        string password = ApiFactory.UserPassword,
        string? code = null,
        string? recoveryCode = null) =>
        client.PostAsJsonAsync("/api/auth/login",
            new { email, password, organizationId = ApiFactory.OrgA, code, recoveryCode });

    private async Task<(string Secret, IReadOnlyList<string> RecoveryCodes)> EnableMfaAsync(HttpClient client)
    {
        var access = await AccessTokenAsync(await LoginAsync(client));
        var setup = await (await PostAsync(client, access, "/api/account/mfa/setup", new { password = ApiFactory.UserPassword }))
            .Content.ReadFromJsonAsync<MfaSetupResponse>();
        var enabled = await PostAsync(client, access, "/api/account/mfa/enable", new { code = CurrentCode(setup!.Secret) });
        enabled.EnsureSuccessStatusCode();

        return (setup.Secret, (await enabled.Content.ReadFromJsonAsync<RecoveryCodesResponse>())!.RecoveryCodes);
    }

    private string CurrentCode(string base32Secret)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var bits = string.Concat(base32Secret.Select(x => Convert.ToString(alphabet.IndexOf(x), 2).PadLeft(5, '0')));
        var secret = bits.Chunk(8).Where(x => x.Length == 8).Select(x => Convert.ToByte(new string(x), 2)).ToArray();

        return Totp.Compute(secret, Totp.StepAt(_factory.Clock.GetUtcNow()));
    }

    private static string RefreshToken(HttpResponseMessage response) =>
        response.Headers.GetValues("Set-Cookie").Single().Split(';')[0].Split('=', 2)[1];

    private static async Task<string> AccessTokenAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<AuthSessionResponse>())!.AccessToken;

    private static Task<HttpResponseMessage> RefreshAsync(HttpClient client, string token) =>
        SendWithCookieAsync(client, "/api/auth/refresh", token);

    private static Task<HttpResponseMessage> SendWithCookieAsync(HttpClient client, string path, string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("Cookie", $"socialops_refresh={token}");

        return client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> GetInboxAsync(HttpClient client, string accessToken) =>
        SendAsync(client, HttpMethod.Get, accessToken, "/api/conversations");

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string accessToken, string path, object body) =>
        SendAsync(client, HttpMethod.Post, accessToken, path, body);

    private static Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string accessToken, string path, object? body = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        return client.SendAsync(request);
    }

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString();

    private static async Task<(int, string?, string?, string?)> ProblemAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();

        return ((int)response.StatusCode, body.GetProperty("title").GetString(),
            body.GetProperty("detail").GetString(), body.GetProperty("code").GetString());
    }

    private async Task<IReadOnlyList<string>> EventTypesAsync()
    {
        IReadOnlyList<string> types = [];
        await WithDbAsync(async db => types = await db.SecurityEvents.Select(x => x.EventType).ToListAsync());

        return types;
    }

    private async Task WithDbAsync(Func<SocialOpsDbContext, Task> action)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<SocialOpsDbContext>());
    }
}
