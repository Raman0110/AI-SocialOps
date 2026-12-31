using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace SocialOps.Api.Shared.Auth;

// Time-based one-time passwords (RFC 6238) with the parameters every authenticator app
// supports: SHA-1, 6 digits, 30 seconds.
public static class Totp
{
    private const int StepSeconds = 30;
    private const int Digits = 6;
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static byte[] GenerateSecret() => RandomNumberGenerator.GetBytes(20);

    public static long StepAt(DateTimeOffset time) => time.ToUnixTimeSeconds() / StepSeconds;

    public static string Compute(byte[] secret, long step)
    {
        Span<byte> counter = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);

        Span<byte> hash = stackalloc byte[HMACSHA1.HashSizeInBytes];
        HMACSHA1.HashData(secret, counter, hash);

        var offset = hash[^1] & 0x0F;
        var binary = BinaryPrimitives.ReadInt32BigEndian(hash[offset..]) & 0x7FFFFFFF;

        return (binary % 1_000_000).ToString().PadLeft(Digits, '0');
    }

    // Accepts one step of clock drift either way. Returns the matching step so the caller can
    // refuse it next time: a code must work only once (RFC 6238, section 5.2).
    public static long? FindStep(byte[] secret, string code, DateTimeOffset now, long lastUsedStep)
    {
        var candidate = Encoding.UTF8.GetBytes(code);
        var current = StepAt(now);
        long? match = null;

        for (var step = current - 1; step <= current + 1; step++)
        {
            var expected = Encoding.UTF8.GetBytes(Compute(secret, step));

            if (CryptographicOperations.FixedTimeEquals(candidate, expected) && step > lastUsedStep)
            {
                match = step;
            }
        }

        return match;
    }

    public static string ToBase32(ReadOnlySpan<byte> data)
    {
        var result = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = 0, bits = 0;

        foreach (var value in data)
        {
            buffer = (buffer << 8) | value;
            bits += 8;

            while (bits >= 5)
            {
                bits -= 5;
                result.Append(Base32Alphabet[(buffer >> bits) & 31]);
            }

            buffer &= (1 << bits) - 1;
        }

        if (bits > 0)
        {
            result.Append(Base32Alphabet[(buffer << (5 - bits)) & 31]);
        }

        return result.ToString();
    }
}
