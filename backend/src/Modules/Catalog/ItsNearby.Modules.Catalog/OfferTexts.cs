using System.Text;
using System.Text.RegularExpressions;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Catalog;

/// <summary>How a public text field may hold a link (security review ST-060 S-3).</summary>
public enum LinkRule
{
    /// <summary>
    /// Titles, names, brand, model, units, attribute values and batch notes: no URL-shaped text at all.
    /// </summary>
    NoLinks,

    /// <summary>
    /// Descriptions: no chat link (<c>wa.me</c>, WhatsApp, Telegram) and no <c>tel:</c> or <c>mailto:</c>; a plain
    /// website domain is left to moderation (ST-064, ST-071), as S-3 states.
    /// </summary>
    NoChatLinks
}

/// <summary>
/// A public text field's limits: the field's name in <c>errors[]</c>, its lengths, its link rule, and whether it may
/// hold line breaks (descriptions only, DEC-062).
/// </summary>
public sealed record TextRule(string Field, int MinLength, int MaxLength, LinkRule Links = LinkRule.NoLinks,
    bool AllowsLineBreaks = false);

/// <summary>
/// The checks every provider-typed public text gets (DEC-032, S-3): NFKC and trimmed first, so a full-width or
/// compatibility spelling counts as what it is; then its length (UTF-16 code units, as every API length here); then
/// no phone or email (<see cref="ContactText"/>) and no link by its <see cref="LinkRule"/> (read across the
/// Kannada joiners), the more telling refusal first; then only characters <see cref="VisibleText"/> allows
/// (DEC-062, S-83). A guest sees these texts before the sign-in gate for contacts (ADR-12). Each field is checked
/// on its own: a number split across two fields passes, which S-3 notes and accepts.
/// </summary>
public static partial class OfferTexts
{
    /// <summary>The text as stored: NFKC, trimmed.</summary>
    public static string Normalised(string text) => text.Normalize(NormalizationForm.FormKC).Trim();

    /// <summary>The field's error code, or null when the (normalised) text passes.</summary>
    public static string? CodeOf(string normalised, TextRule rule)
    {
        if (normalised.Length < rule.MinLength)
            return normalised.Length == 0 ? FieldCodes.Required : FieldCodes.TooShort;
        if (normalised.Length > rule.MaxLength) return FieldCodes.TooLong;
        if (ContactText.HasContactDetails(normalised)) return FieldCodes.ContactDetailsNotAllowed;
        var linkText = VisibleText.WithoutJoiners(normalised);
        var hasLink = rule.Links == LinkRule.NoLinks ? HasLink(linkText) : HasChatLink(linkText);
        if (hasLink) return FieldCodes.LinkNotAllowed;
        return VisibleText.IsAllowed(normalised, rule.AllowsLineBreaks) ? null : FieldCodes.Invalid;
    }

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
