namespace SocialOps.Api.Shared.Auth;

public static class SocialOpsRoles
{
    public const string Owner = "Owner";
    public const string Admin = "Admin";
    public const string Agent = "Agent";
    public const string Viewer = "Viewer";

    // For the AI service's API key only, never for people. It reads and proposes through the
    // agent tools and can do nothing else, so a hijacked AI service cannot act on its own.
    public const string AiAgent = "AiAgent";

    public static readonly string[] TenantReaders =
    [
        Owner,
        Admin,
        Agent,
        Viewer
    ];

    public static readonly string[] TenantOperators =
    [
        Owner,
        Admin,
        Agent
    ];

    public static readonly string[] AgentToolUsers =
    [
        ..TenantOperators,
        AiAgent
    ];

    public static readonly string[] TenantAdmins =
    [
        Owner,
        Admin
    ];
}
