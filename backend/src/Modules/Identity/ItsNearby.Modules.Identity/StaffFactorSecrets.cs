using System.Security.Cryptography;
using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// The staff factor's secrets (design ST-091 §3, security review S-1/S-3): the TOTP seed encrypted with AES-GCM and
/// bound to its row and column (DB-00.9), and enrolment codes kept only as an HMAC with the server pepper.
/// </summary>
public sealed class StaffFactorSecrets(FieldEncryptor encryptor, SecretHasher hasher)
{
    public EncryptedValue Encrypt(Guid factorId, byte[] secret) =>
        encryptor.Encrypt(Convert.ToBase64String(secret), AssociatedData(factorId));

    public byte[] Decrypt(Guid factorId, byte[] ciphertext, short keyVersion) =>
        Convert.FromBase64String(encryptor.Decrypt(new EncryptedValue(ciphertext, keyVersion),
            AssociatedData(factorId)));

    public byte[] HashEnrolmentCode(string normalisedCode) => hasher.HashEnrolmentCode(normalisedCode);

    private static string AssociatedData(Guid factorId) => $"identity.staff_factors.secret_ciphertext:{factorId}";
}

/// <summary>
/// One-time enrolment codes (S-1): 128 random bits in base32, given out of band. Spaces, hyphens and case don't
/// matter when typed back.
/// </summary>
public static class StaffEnrolmentCodes
{
    private const int CodeBytes = 16;

    public static string New() => Totp.Base32(RandomNumberGenerator.GetBytes(CodeBytes));

    /// <summary>The code as stored, or null when it can't be one.</summary>
    public static string? Normalise(string? code)
    {
        if (code is null) return null;
        var normalised = new string(code.Where(character => character is not (' ' or '-')).ToArray())
            .ToUpperInvariant();
        return normalised.Length == ExpectedLength && normalised.All(IsBase32) ? normalised : null;
    }

    private static readonly int ExpectedLength = (CodeBytes * 8 + 4) / 5;

    private static bool IsBase32(char character) => character is (>= 'A' and <= 'Z') or (>= '2' and <= '7');
}
