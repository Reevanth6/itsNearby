using System.Text;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// A place's names on the map (ST-083 design §9.4, rules 6 to 8): the two we would show, every name it has in any
/// language, and those names as keys.
/// </summary>
public sealed record StarterNames(string Shown, string? ShownKn, IReadOnlyList<string> All, IReadOnlyList<string> Keys)
{
    public const int MinimumLength = 2;
    public const int MaximumLength = BusinessFieldRules.MaximumNameLength;

    /// <summary>
    /// The names, or null when the one we would show, in either language, can't be: too short or long, without a
    /// letter, or with a phone number, an e-mail, a link, a character that doesn't show itself or a letter that isn't
    /// Latin or Kannada (security S-6, C-6, F-7).
    /// </summary>
    public static StarterNames? Of(IReadOnlyDictionary<string, string> tags)
    {
        var shown = Normalised(tags.GetValueOrDefault("name:en") ?? tags.GetValueOrDefault("name") ?? "");
        var shownKn = tags.TryGetValue("name:kn", out var kannada) ? Normalised(kannada) : null;
        if (!IsUsable(shown) || (shownKn is not null && !IsUsable(shownKn))) return null;
        var all = tags.Where(tag => IsNameKey(tag.Key)).SelectMany(tag => tag.Value.Split(';')).ToList();
        return new StarterNames(shown, shownKn, all, KeysOf(all));
    }

    /// <summary>
    /// A name for comparing: its words run together in lower case, without spaces and punctuation. "Sri Krishna
    /// Bhavan" and "Sri-Krishna  Bhavan." are one. Empty when the name has no letter and no digit.
    /// </summary>
    public static string KeyOf(string name) => string.Concat(BarredWords.WordsOf(name));

    /// <summary>The keys of these names, each once; a name that isn't there or has no key gives none.</summary>
    public static IReadOnlyList<string> KeysOf(params IEnumerable<string?> names) =>
        [.. names.Select(name => KeyOf(name ?? "")).Where(key => key.Length > 0).Distinct(StringComparer.Ordinal)];

    /// <summary>Whether a text from the map may stand on a page: one visible line, no contact and no link.</summary>
    public static bool IsPlainText(string text) =>
        VisibleText.IsAllowed(text) && !ContactText.HasContactDetails(text)
        && !LinkText.HasLink(VisibleText.WithoutJoiners(text));

    private static bool IsUsable(string name) =>
        name.Length is >= MinimumLength and <= MaximumLength && name.Any(char.IsLetter) && IsPlainText(name)
        && BarredWords.WithoutAccents(name).All(IsOurs);

    /// <summary>
    /// Of letters only the Latin and the Kannada ones, which is what our pages are written in. Another may look like
    /// one of them and pass the list of barred words: a Cyrillic "e" in "Wine", or a letter in a box, which lies
    /// beyond the 16 bits of a <c>char</c>.
    /// </summary>
    private static bool IsOurs(char character) => char.IsLetter(character)
        ? char.IsAsciiLetter(character) || character is >= '\u0C80' and <= '\u0CFF'
        : !char.IsSurrogate(character);

    private static string Normalised(string name) => name.Normalize(NormalizationForm.FormKC).Trim();

    /// <summary>
    /// <c>name</c>, <c>name:ta</c>, <c>name_1</c>, <c>alt_name</c>, <c>old_name:kn</c>; not <c>name:etymology</c>,
    /// whom the place is named after, nor <c>addr:housename</c>.
    /// </summary>
    private static bool IsNameKey(string key)
    {
        var stem = key.Split(':')[0];
        return (stem == "name" || stem.StartsWith("name_", StringComparison.Ordinal)
                               || stem.EndsWith("_name", StringComparison.Ordinal))
               && !key.StartsWith("name:etymology", StringComparison.Ordinal);
    }
}
