namespace SocialOps.Api.Shared.Auth;

public static class SocialOpsPolicies
{
    public const string TenantReader = "TenantReader";
    public const string TenantOperator = "TenantOperator";
    public const string TenantAdmin = "TenantAdmin";
    public const string AgentTools = "AgentTools";

    // An operator who is a signed-in person. Machine keys never qualify, whatever their role.
    public const string HumanOperator = "HumanOperator";
}
