using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// RFC 6238 time-based one-time codes with the defaults every authenticator app supports: HMAC-SHA1, 6 digits,
/// 30-second steps (design ST-091 §2). A code matches the current step or one either side (clock drift), and only a
/// step later than the last one used, so a code can't be replayed (architect §9).
/// </summary>
public static class Totp
{
    public const int StepSeconds = 30;
    public const int Digits = 6;
    public const int SecretBytes = 20;
    private const int DriftSteps = 1;
    private const int CodeModulus = 1_000_000;
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static byte[] NewSecret() => RandomNumberGenerator.GetBytes(SecretBytes);

    public static long StepAt(DateTimeOffset time) => time.ToUnixTimeSeconds() / StepSeconds;

    /// <summary>The code for one step (RFC 4226 §5.3 dynamic truncation).</summary>
    public static string CodeAt(byte[] secret, long step)
    {
        Span<byte> counter = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(counter, step);
        Span<byte> hash = stackalloc byte[HMACSHA1.HashSizeInBytes];
        HMACSHA1.HashData(secret, counter, hash);
        var offset = hash[^1] & 0x0F;
        var binary = BinaryPrimitives.ReadInt32BigEndian(hash[offset..]) & 0x7FFF_FFFF;
        return (binary % CodeModulus).ToString($"D{Digits}");
    }

    /// <summary>
    /// The step the code belongs to, within the drift window and after <paramref name="lastUsedStep"/>, else null.
    /// Each candidate is compared in constant time.
    /// </summary>
    public static long? MatchingStep(byte[] secret, string code, DateTimeOffset now, long? lastUsedStep)
    {
        if (code.Length != Digits || !code.All(char.IsAsciiDigit)) return null;
        var current = StepAt(now);
        long? matched = null;
        for (var step = current - DriftSteps; step <= current + DriftSteps; step++)
        {
            var isMatch = CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(CodeAt(secret, step)), Encoding.ASCII.GetBytes(code));
            if (isMatch && step > (lastUsedStep ?? long.MinValue)) matched = step;
        }
        return matched;
    }

    /// <summary>RFC 4648 base32 without padding, as authenticator apps take a key typed in by hand.</summary>
    public static string Base32(byte[] secret)
    {
        var text = new StringBuilder((secret.Length * 8 + 4) / 5);
        int buffer = 0, bitCount = 0;
        foreach (var value in secret)
        {
            buffer = (buffer << 8) | value;
            bitCount += 8;
            while (bitCount >= 5)
            {
                text.Append(Base32Alphabet[(buffer >> (bitCount - 5)) & 0x1F]);
                bitCount -= 5;
            }
        }
        if (bitCount > 0) text.Append(Base32Alphabet[(buffer << (5 - bitCount)) & 0x1F]);
        return text.ToString();
    }

    /// <summary>The key URI apps scan from a QR code (issuer and label, never the phone number).</summary>
    public static string KeyUri(byte[] secret, string label) =>
        $"otpauth://totp/{Uri.EscapeDataString($"{Issuer}:{label}")}?secret={Base32(secret)}"
        + $"&issuer={Issuer}&algorithm=SHA1&digits={Digits}&period={StepSeconds}";

    public const string Issuer = "itsNearby";
}
