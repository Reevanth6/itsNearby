using System.Text.RegularExpressions;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// Which links a business may ask customers to be shown (ST-121 design §4; DEC-032, DEC-107): one that staff read is
/// the one a browser opens. So no user name before the host, no hidden character, no backslash, no other port, and a
/// host that is a public name, never an IP address in any notation.
/// </summary>
public static partial class WebsiteLink
{
    public const int MaximumLength = 500;

    private const string Prefix = "https://";
    private const string Field = "website";

    /// <summary>
    /// What is wrong with the link, naming its field and never repeating it (security review ST-053 S-29); null when
    /// it is fine.
    /// </summary>
    public static Error? ProblemOf(string text)
    {
        if (text.Length > MaximumLength)
            return ProviderErrors.FieldValidation(Field, ProviderFieldCodes.TooLong,
                $"website must be at most {MaximumLength} characters.");
        if (!text.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) || text.Any(char.IsWhiteSpace)
            || !Uri.TryCreate(text, UriKind.Absolute, out var address))
            return ProviderErrors.FieldValidation(Field, ProviderFieldCodes.HttpsRequired,
                "website must be an https:// address.");
        if (!IsPlain(text) || address.UserInfo.Length > 0 || !address.IsDefaultPort
            || AsciiHostOf(address) is not { } host || !PublicHostRegex().IsMatch(host))
            return ProviderErrors.FieldValidation(Field, ProviderFieldCodes.Invalid,
                "website must be the plain address of a page, without a user name, a port or hidden characters.");
        return ContactText.IsMessagingHost(host) ? ProviderErrors.ContactDetails(Field) : null;
    }

    /// <summary>
    /// The host a browser opens, in its ASCII form, so a look-alike letter shows as <c>xn--…</c>; null for a stored
    /// text that is no address or names no host.
    /// </summary>
    public static string? HostOf(string link) =>
        Uri.TryCreate(link, UriKind.Absolute, out var address) ? AsciiHostOf(address) : null;

    // Uri takes some hosts that have no ASCII form, a lone soft hyphen for one, and throws only when asked for it.
    private static string? AsciiHostOf(Uri address)
    {
        try
        {
            return address.IdnHost;
        }
        catch (UriFormatException)
        {
            return null;
        }
    }

    // A browser reads a backslash as a slash, and the joiners VisibleText allows for Kannada show nothing in a link.
    private static bool IsPlain(string text) =>
        VisibleText.IsAllowed(text) && VisibleText.WithoutJoiners(text) == text && !text.Contains('\\');

    // The last part decides whether a browser reads a number as an IP address ("127.1", "0x7f.1"), so it is letters.
    [GeneratedRegex(@"\A(?:[a-z0-9_-]+\.)+(?:[a-z]{2,63}|xn--[a-z0-9-]+)\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PublicHostRegex();
}
