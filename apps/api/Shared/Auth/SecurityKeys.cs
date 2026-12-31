using System.Security.Cryptography;
using System.Text;

namespace SocialOps.Api.Shared.Auth;

// One configured secret, one derived key per purpose (HKDF, RFC 5869), so a weakness in how
// one key is used never exposes the other.
public sealed class SecurityKeys
{
    public const string MasterKeySetting = "Security:MasterKey";

    public SecurityKeys(IConfiguration configuration)
    {
        var master = Encoding.UTF8.GetBytes(configuration[MasterKeySetting] ?? string.Empty);

        if (master.Length < 32)
        {
            throw new InvalidOperationException($"{MasterKeySetting} must contain at least 32 bytes.");
        }

        MfaEncryption = Derive(master, "socialops/mfa-secret-encryption/v1");
        AuditChain = Derive(master, "socialops/security-event-chain/v1");
    }

    public byte[] MfaEncryption { get; }

    public byte[] AuditChain { get; }

    private static byte[] Derive(byte[] master, string purpose) =>
        HKDF.DeriveKey(HashAlgorithmName.SHA256, master, 32, info: Encoding.UTF8.GetBytes(purpose));
}
