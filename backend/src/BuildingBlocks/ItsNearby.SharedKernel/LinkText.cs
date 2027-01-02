using System.Text.RegularExpressions;

namespace ItsNearby.SharedKernel;

/// <summary>
/// Whether a public text holds a link (security review ST-060 S-3). Give it the text without the Kannada joiners
/// (<see cref="VisibleText.WithoutJoiners"/>), so that one can't hide a domain.
/// </summary>
public static partial class LinkText
{
    /// <summary>URL-shaped text: a scheme, <c>www.</c>, or a dotted domain with a common top-level domain.</summary>
    public static bool HasLink(string text) =>
        text.Contains("://", StringComparison.Ordinal) || text.Contains("www.", StringComparison.OrdinalIgnoreCase)
        || DottedDomainRegex().IsMatch(text) || HasChatLink(text);

    /// <summary>A chat or call link: <c>wa.me</c>, WhatsApp, Telegram, <c>tel:</c>, <c>mailto:</c>.</summary>
    public static bool HasChatLink(string text) => ChatLinkRegex().IsMatch(text);

    // A name, a dot and a common top-level domain, not inside a longer word: "t.me/shop", "instagram.com/shop",
    // "bit.ly/x", "shop.in". "No.1" and "Rs.20" are not domains.
    private const string TopLevelDomains =
        "com|in|net|org|co|me|io|app|shop|store|xyz|info|biz|online|site|link|ly|gl|to|be|page";

    [GeneratedRegex(@"(?<![\p{L}\p{N}])[\p{L}\p{N}-]+(?:\.[\p{L}\p{N}-]+)*\.(?:" + TopLevelDomains
        + @")(?![\p{L}\p{N}])", RegexOptions.IgnoreCase)]
    private static partial Regex DottedDomainRegex();

    [GeneratedRegex(@"(?<![\p{L}\p{N}-])(?:wa\.me|(?:[\p{L}\p{N}-]+\.)*whatsapp\.com|t\.me|telegram\.me)"
        + @"(?![\p{L}\p{N}-])|\b(?:tel|mailto):", RegexOptions.IgnoreCase)]
    private static partial Regex ChatLinkRegex();
}
