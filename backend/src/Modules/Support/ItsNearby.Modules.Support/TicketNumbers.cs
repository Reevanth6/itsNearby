using System.Security.Cryptography;

namespace ItsNearby.Modules.Support;

/// <summary>
/// Grievance ticket numbers (ST-080 design §3, §10): <c>GRV-</c> and 8 random characters from an alphabet without
/// look-alikes (no 0/O, 1/I). Never sequential, so tickets can't be counted or guessed; about 10^12 of them.
/// </summary>
/// <remarks>A singleton, not static, so a test can hand out a number that clashes.</remarks>
internal class TicketNumbers
{
    public const string Prefix = "GRV-";
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private const int RandomLength = 8;

    public virtual string New() => Prefix + RandomNumberGenerator.GetString(Alphabet, RandomLength);

    /// <summary>The stored form of a typed number (upper-case, trimmed), or null when it can't be one.</summary>
    public static string? Normalise(string? typed)
    {
        var candidate = typed?.Trim().ToUpperInvariant();
        if (candidate is null || candidate.Length != Prefix.Length + RandomLength) return null;
        if (!candidate.StartsWith(Prefix, StringComparison.Ordinal)) return null;
        return candidate[Prefix.Length..].All(Alphabet.Contains) ? candidate : null;
    }
}
