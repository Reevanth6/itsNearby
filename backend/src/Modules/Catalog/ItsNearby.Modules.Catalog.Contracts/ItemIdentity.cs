using System.Globalization;
using System.Text;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Catalog.Contracts;

/// <summary>What identifies an item within a business (design §9.1, A-2).</summary>
public sealed record ItemIdentityParts(
    Guid CategoryId,
    string Kind,
    string Name,
    string? Brand,
    string? Model,
    IReadOnlyDictionary<string, string> IdentityAttributes);

/// <summary>
/// <c>catalog_items.identity_key</c> (design §9.1 as corrected by A-2): two offers of a business share an item only
/// when the key is equal.
/// <list type="bullet">
/// <item>Brand and model both given: <c>brand|model|categoryId|kind|key=value…</c>, so SR-4's <c>brand|model|</c>
/// prefix finds it, the model segment always ends with <c>|</c> (<c>hs1200</c> never prefixes <c>hs12000</c>), and an
/// item of another category or kind is another item.</item>
/// <item>Otherwise: <c>name:brand|name|categoryId|kind|key=value…</c>, so "Tata Salt" and "Tata Tea" stay two items.
/// The identity attributes are in this form too (the design's §9.1 omits them; without them a change of an identity
/// attribute would find the same item and be lost, ST-060 slice 1 note in §23).</item>
/// </list>
/// Every part is NFKC, lower-cased, with digits of every script folded to ASCII; brand and model also lose spaces and
/// punctuation ("HS-1200" is "hs1200"); a name keeps single spaces between words; identity attributes are sorted by
/// key.
/// </summary>
public static class ItemIdentity
{
    private const string NamePrefix = "name:";

    public static string KeyOf(ItemIdentityParts parts)
    {
        var brand = Compact(parts.Brand);
        var model = Compact(parts.Model);
        var tail = new StringBuilder()
            .Append(parts.CategoryId.ToString("D")).Append('|').Append(parts.Kind.ToLowerInvariant());
        foreach (var (key, value) in parts.IdentityAttributes.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            tail.Append('|').Append(key).Append('=').Append(Words(value));
        return brand.Length > 0 && model.Length > 0
            ? $"{brand}|{model}|{tail}"
            : $"{NamePrefix}{brand}|{Words(parts.Name)}|{tail}";
    }

    /// <summary>
    /// 07 SR-4 (ST-060 design §23.14 item 2): the start every key of this brand and model has, <c>brand|model|</c>,
    /// for search's exact-model path; null when either part has no letter or digit. Built by the same rule as
    /// <see cref="KeyOf"/>, so the two can't drift apart.
    /// </summary>
    public static string? ModelPrefixOf(string? brand, string? model)
    {
        var compactBrand = Compact(brand);
        var compactModel = Compact(model);
        return compactBrand.Length > 0 && compactModel.Length > 0 ? $"{compactBrand}|{compactModel}|" : null;
    }

    /// <summary>Letters (with their marks) and digits only: spaces and punctuation go.</summary>
    private static string Compact(string? text)
    {
        var folded = Folded(text);
        var builder = new StringBuilder(folded.Length);
        foreach (var character in folded.Where(IsWordCharacter)) builder.Append(character);
        return builder.ToString();
    }

    /// <summary>Words separated by single spaces.</summary>
    private static string Words(string? text) =>
        string.Join(' ', Folded(text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private static string Folded(string? text) =>
        text is null ? "" : ContactText.AsciiDigits(text.Normalize(NormalizationForm.FormKC)).ToLowerInvariant().Trim();

    private static bool IsWordCharacter(char character) =>
        char.IsLetterOrDigit(character) || CharUnicodeInfo.GetUnicodeCategory(character)
            is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;
}
