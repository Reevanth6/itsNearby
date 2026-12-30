namespace ItsNearby.Modules.Search;

/// <summary>
/// BUG-084 (DEC-110; design Docs/design/BUG-007-second-look.md §3.3): a query none of whose words the catalog knows, and
/// which of them to ask the listings about. "Toor" and "dal" are in no category, brand or synonym, but shops sell it, so
/// "toor dal urgent" is searched as "toor dal".
/// </summary>
/// <param name="Words">The whole query, its place and its shop word included.</param>
/// <param name="UnknownPositions">The words that may be left out.</param>
public sealed record ListedWordsQuestion(IReadOnlyList<string> Words, IReadOnlyList<int> UnknownPositions)
{
    /// <summary>A shorter word ("kg", "in") is in many listings and names none of them.</summary>
    public const int MinAskedLength = 3;

    /// <summary>A query of more such words is no thing's name: the listings aren't asked, which bounds the read.</summary>
    public const int MaxAskedWords = 8;

    /// <summary>The words to ask about: "toor", but not "and", "kg" or "500".</summary>
    public required IReadOnlyList<string> AskedWords { get; init; }

    /// <summary>Whether a word may name a thing for sale; the catalog's common words are left out by the caller.</summary>
    public static bool MayName(string word) => word.Length >= MinAskedLength && !word.Any(char.IsDigit);

    /// <summary>
    /// The query without the unknown words that no listing has. Null when no listing has any, as nothing is left to
    /// search for, or when they have every one: then nothing found is the truth.
    /// </summary>
    public string? TextWith(IReadOnlySet<string> listedWords)
    {
        var leftOut = UnknownPositions.Where(position => !listedWords.Contains(Words[position])).ToHashSet();
        if (leftOut.Count == 0 || leftOut.Count == UnknownPositions.Count) return null;
        return string.Join(' ', Words.Where((_, position) => !leftOut.Contains(position)));
    }
}
