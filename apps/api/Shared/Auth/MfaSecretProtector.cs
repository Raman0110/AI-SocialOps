using System.Security.Cryptography;

namespace SocialOps.Api.Shared.Auth;

// Encrypts authenticator secrets at rest with AES-256-GCM. The user id is authenticated with the
// ciphertext, so a value copied onto another user's row does not decrypt.
public sealed class MfaSecretProtector(SecurityKeys keys)
{
    private const int NonceSize = 12;
    private const int TagSize = 16;

    public string Protect(Guid userId, byte[] secret)
    {
        var output = new byte[NonceSize + TagSize + secret.Length];
        var nonce = output.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(keys.MfaEncryption, TagSize);
        aes.Encrypt(
            nonce,
            secret,
            output.AsSpan(NonceSize + TagSize),
            output.AsSpan(NonceSize, TagSize),
            userId.ToByteArray());

        return Convert.ToBase64String(output);
    }

    public byte[] Unprotect(Guid userId, string value)
    {
        var input = Convert.FromBase64String(value);
        var secret = new byte[input.Length - NonceSize - TagSize];

        using var aes = new AesGcm(keys.MfaEncryption, TagSize);
        aes.Decrypt(
            input.AsSpan(0, NonceSize),
            input.AsSpan(NonceSize + TagSize),
            input.AsSpan(NonceSize, TagSize),
            secret,
            userId.ToByteArray());

        return secret;
    }
}
