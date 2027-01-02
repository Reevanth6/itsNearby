using System.Text;
using System.Text.RegularExpressions;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The street a starter listing shows (ST-083 design §9.4, rule 6; security review C-4, C-5, F-4). Never a house
/// number: with one, a shop's line would be an address. A street that can't be shown is dropped, and the place stays.
/// A change here takes a new <see cref="StarterPlaceRules.Version"/>.
/// </summary>
public static partial class StarterStreets
{
    /// <summary>The longest street a branch can hold (<c>provider.branches.public_address_text</c>).</summary>
    private const int MaximumLength = 300;

    /// <summary>
    /// A house number for certain: "#12", "No. 12 Main Road", "Shop 3", and a floor or a door of any name.
    /// </summary>
    private const string HouseNumberPattern =
        @"#|\b(?:no|site|shop|house|building|bldg)\b[\s.:,-]*\d|\b(?:flat|floor|door|plot)\b";

    /// <summary>
    /// The numbers that roads and areas here are called by: "5th Cross", "80 Feet Road", "27 Main", "5B Road", "3rd
    /// Block", "Sector 2", "NH 44". Any other digit counts as a house number. "12 St Marks Road" has one: only "1st"
    /// in one piece is an ordinal.
    /// </summary>
    private const string RoadNumberPattern =
        @"\d+\s*(?:th|nd|rd)\b|\d+st\b|\d+\s*ನೇ|\d+\s*(?:ft|feet|foot)\b"
        + @"|\d+\s*[a-z]?\s*(?:main|cross|road|street|block|phase|stage|sector)\b"
        + @"|\b(?:phase|stage|sector|nh|sh)[\s-]*\d+\b";

    /// <summary>All that decides here, for the test of <see cref="StarterPlaceRules.Version"/>.</summary>
    internal static IEnumerable<string> Lists => [HouseNumberPattern, RoadNumberPattern, $"{MaximumLength}"];

    /// <summary>The street's name, or null when there is none to show.</summary>
    public static string? Of(IReadOnlyDictionary<string, string> tags)
    {
        if (!tags.TryGetValue("addr:street", out var raw)) return null;
        var street = raw.Normalize(NormalizationForm.FormKC).Trim(); // can be longer than the map's own text
        return street.Length is >= StarterNames.MinimumLength and <= MaximumLength
               && StarterNames.IsPlainText(street) && !HasHouseNumber(street)
            ? street
            : null;
    }

    private static bool HasHouseNumber(string street) =>
        HouseNumberRegex().IsMatch(street) || RoadNumberRegex().Replace(street, " ").Any(char.IsDigit);

    [GeneratedRegex(HouseNumberPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex HouseNumberRegex();

    [GeneratedRegex(RoadNumberPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RoadNumberRegex();
}
