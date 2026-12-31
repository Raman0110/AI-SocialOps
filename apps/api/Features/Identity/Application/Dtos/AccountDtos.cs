namespace SocialOps.Api.Features.Identity.Application.Dtos;

public sealed record AccountSecurityResponse(
    bool MfaEnabled,
    int RecoveryCodesLeft,
    IReadOnlyList<AccountSessionResponse> Sessions);

public sealed record AccountSessionResponse(
    Guid Id,
    bool IsCurrent,
    DateTime CreatedAt,
    DateTime LastActiveAt,
    string? IpAddress,
    string? UserAgent);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record BeginMfaSetupRequest(string Password);

public sealed record MfaSetupResponse(string Secret, string Uri);

public sealed record EnableMfaRequest(string Code);

public sealed record RecoveryCodesResponse(IReadOnlyList<string> RecoveryCodes);

public sealed record DisableMfaRequest(string Password, string Code);
