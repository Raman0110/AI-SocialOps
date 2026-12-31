using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SocialOps.Api.Features.Conversations.Domain;
using SocialOps.Api.Features.Customers.Domain;
using SocialOps.Api.Features.Identity.Application.Dtos;
using SocialOps.Api.Features.Identity.Domain;
using SocialOps.Api.Features.OutboundMessages.Application.Abstractions;
using SocialOps.Api.Features.Organizations.Domain;
using SocialOps.Api.Features.SocialAccounts.Domain;
using SocialOps.Api.Shared.Data;

namespace SocialOps.Api.Tests;

public sealed class ApiFactory : WebApplicationFactory<Program>
{
    public static readonly Guid OrgA = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    public static readonly Guid OrgB = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");

    public const string KeyA = "key-org-a";
    public const string KeyB = "key-org-b";
    public const string ViewerKeyA = "key-org-a-viewer";
    public const string InstagramAppSecret = "test-app-secret";
    public const string InstagramVerifyToken = "test-verify-token";
    public const string AiAgentKeyA = "key-org-a-ai-agent";
    public const string AdminKeyA = "key-org-a-admin";
    public const string AdminKeyB = "key-org-b-admin";
    public const string UserEmail = "owner@example.com";
    public const string UserPassword = "StrongPassword123!";
    public static readonly Guid UserId = Guid.Parse("cccccccc-0000-0000-0000-000000000001");

    public Guid ConversationA { get; } = Guid.NewGuid();
    public Guid ConversationB { get; } = Guid.NewGuid();

    public FakeOutboundSender Sender { get; } = new();

    public TestClock Clock { get; } = new();

    // High enough that only the rate limit test, which lowers it, ever notices.
    public int CredentialsPerMinute { get; init; } = 1000;
    public int AiPerMinute { get; init; } = 1000;

    private readonly string _databaseName = Guid.NewGuid().ToString();
    private bool _seeded;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        // UseSetting is applied before Program's top-level code reads configuration;
        // ConfigureAppConfiguration runs too late for the eager checks in AddPersistence.
        foreach (var (key, value) in new Dictionary<string, string>
            {
                ["ConnectionStrings:DefaultConnection"] = "Host=unused",
                ["Agent:BaseUrl"] = "http://localhost:1",
                ["Agent:ApiKey"] = "test-agent-service-key",
                ["Security:MasterKey"] = "testing-only-socialops-master-key-at-least-32-bytes",
                ["RateLimiting:CredentialsPerMinute"] = CredentialsPerMinute.ToString(),
                ["RateLimiting:AiPerMinute"] = AiPerMinute.ToString(),
                ["Authentication:Jwt:Issuer"] = "SocialOps.Tests",
                ["Authentication:Jwt:Audience"] = "SocialOps.Tests",
                ["Authentication:Jwt:SigningKey"] = "testing-only-socialops-signing-key-at-least-32-bytes",
                ["Authentication:Jwt:AccessTokenMinutes"] = "60",
                // Tests run the delivery service themselves instead of racing the worker.
                ["Outbound:AutomaticRetries"] = "false",
                ["Instagram:AppSecret"] = InstagramAppSecret,
                ["Instagram:VerifyToken"] = InstagramVerifyToken,
                ["Authentication:ApiKey:Keys:9:Key"] = AiAgentKeyA,
                ["Authentication:ApiKey:Keys:9:OrganizationId"] = OrgA.ToString(),
                ["Authentication:ApiKey:Keys:9:Role"] = "AiAgent",
                ["Authentication:ApiKey:Keys:0:Key"] = KeyA,
                ["Authentication:ApiKey:Keys:0:OrganizationId"] = OrgA.ToString(),
                ["Authentication:ApiKey:Keys:0:Role"] = "Agent",
                ["Authentication:ApiKey:Keys:1:Key"] = KeyB,
                ["Authentication:ApiKey:Keys:1:OrganizationId"] = OrgB.ToString(),
                ["Authentication:ApiKey:Keys:1:Role"] = "Agent",
                ["Authentication:ApiKey:Keys:2:Key"] = ViewerKeyA,
                ["Authentication:ApiKey:Keys:2:OrganizationId"] = OrgA.ToString(),
                ["Authentication:ApiKey:Keys:2:Role"] = "Viewer",
                ["Authentication:ApiKey:Keys:3:Key"] = AdminKeyA,
                ["Authentication:ApiKey:Keys:3:OrganizationId"] = OrgA.ToString(),
                ["Authentication:ApiKey:Keys:3:Role"] = "Admin",
                ["Authentication:ApiKey:Keys:4:Key"] = AdminKeyB,
                ["Authentication:ApiKey:Keys:4:OrganizationId"] = OrgB.ToString(),
                ["Authentication:ApiKey:Keys:4:Role"] = "Admin",
            })
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureServices(services =>
        {
            var descriptors = services
                .Where(d => d.ServiceType.FullName!.Contains("DbContextOptions") ||
                            d.ServiceType == typeof(SocialOpsDbContext))
                .ToList();

            foreach (var descriptor in descriptors)
            {
                services.Remove(descriptor);
            }

            services.AddSingleton<IOutboundMessageSender>(Sender);
            services.AddSingleton<TimeProvider>(Clock);

            services.AddDbContext<SocialOpsDbContext>(options =>
                options.UseInMemoryDatabase(_databaseName));
        });
    }

    public async Task<HttpClient> CreateClientWithKeyAsync(string? key)
    {
        await EnsureSeededAsync();

        var client = CreateClient();

        if (key is not null)
        {
            client.DefaultRequestHeaders.Add("X-Api-Key", key);
        }

        return client;
    }

    public async Task<HttpClient> SignInAsync(Guid organizationId, string email = UserEmail)
    {
        var client = await CreateClientWithKeyAsync(null);
        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            email,
            password = UserPassword,
            organizationId
        });
        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<AuthSessionResponse>();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", session!.AccessToken);

        return client;
    }

    public async Task<OrganizationMembership> AddMemberAsync(Guid organizationId, string email, MembershipRole role)
    {
        await EnsureSeededAsync();

        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SocialOpsDbContext>();
        var user = new User
        {
            Id = Guid.NewGuid(),
            Name = email.Split('@')[0],
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            PasswordHash = string.Empty
        };
        user.PasswordHash = new Microsoft.AspNetCore.Identity.PasswordHasher<User>()
            .HashPassword(user, UserPassword);
        var membership = new OrganizationMembership
        {
            Id = Guid.NewGuid(),
            User = user,
            UserId = user.Id,
            OrganizationId = organizationId,
            Role = role
        };
        db.OrganizationMemberships.Add(membership);
        await db.SaveChangesAsync();

        return membership;
    }

    private async Task EnsureSeededAsync()
    {
        if (_seeded)
        {
            return;
        }

        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SocialOpsDbContext>();

        AddOrganization(db, OrgA, ConversationA, "a");
        AddOrganization(db, OrgB, ConversationB, "b");
        AddIdentityUser(db);
        await db.SaveChangesAsync();

        _seeded = true;
    }

    private static void AddIdentityUser(SocialOpsDbContext db)
    {
        var user = new User
        {
            Id = UserId,
            Name = "Test Owner",
            Email = UserEmail,
            NormalizedEmail = UserEmail.ToUpperInvariant(),
            PasswordHash = string.Empty
        };
        user.PasswordHash = new Microsoft.AspNetCore.Identity.PasswordHasher<User>()
            .HashPassword(user, UserPassword);

        db.Users.Add(user);
        db.OrganizationMemberships.AddRange(
            new OrganizationMembership
            {
                Id = Guid.NewGuid(),
                User = user,
                OrganizationId = OrgA,
                Role = MembershipRole.Owner
            },
            new OrganizationMembership
            {
                Id = Guid.NewGuid(),
                User = user,
                OrganizationId = OrgB,
                Role = MembershipRole.Viewer
            });
    }

    private static void AddOrganization(SocialOpsDbContext db, Guid orgId, Guid conversationId, string tag)
    {
        var customer = new Customer { Id = Guid.NewGuid(), OrganizationId = orgId, Name = $"Customer {tag}" };
        var account = new SocialAccount
        {
            Id = Guid.NewGuid(),
            OrganizationId = orgId,
            Platform = SocialPlatform.Instagram,
            ExternalAccountId = $"acct-{tag}",
            DisplayName = $"Shop {tag}"
        };
        var identity = new SocialIdentity
        {
            Id = Guid.NewGuid(),
            CustomerId = customer.Id,
            Platform = SocialPlatform.Instagram,
            ExternalUserId = $"user-{tag}",
            Username = $"user_{tag}"
        };

        db.Organizations.Add(new Organization { Id = orgId, Name = $"Org {tag}" });
        db.Customers.Add(customer);
        db.SocialAccounts.Add(account);
        db.SocialIdentities.Add(identity);
        db.Conversations.Add(new Conversation
        {
            Id = conversationId,
            OrganizationId = orgId,
            CustomerId = customer.Id,
            SocialAccountId = account.Id,
            SocialIdentityId = identity.Id
        });
    }
}
