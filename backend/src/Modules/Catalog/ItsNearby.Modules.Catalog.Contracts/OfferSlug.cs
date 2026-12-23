namespace ItsNearby.Modules.Catalog.Contracts;

/// <summary>
/// The words of an offer's page address, <c>/b/{branch}/o/{slug}-{offerId}</c> (UX-WEB-02; ST-066 design §2, A-1).
/// One rule for every public answer, always from the <b>English</b> title, so a Kannada page has the same address and
/// its language links don't redirect. Clients never make a slug; the id is the key, so a renamed offer still opens.
/// </summary>
public static class OfferSlug
{
    /// <summary>As a business's slug.</summary>
    public const int MaximumLength = 60;

    /// <summary>
    /// The title's ASCII letters and digits in lower case, its words joined by single hyphens, cut at the end of a word
    /// where one ends in time; null when nothing is left (a title with no Latin letter or digit).
    /// </summary>
    public static string? Of(string englishTitle)
    {
        var characters = englishTitle.Select(character =>
            char.IsAsciiLetterOrDigit(character) ? char.ToLowerInvariant(character) : '-');
        var words = string.Concat(characters).Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return null;
        var slug = words[0][..Math.Min(words[0].Length, MaximumLength)];
        foreach (var word in words.Skip(1))
        {
            if (slug.Length + 1 + word.Length > MaximumLength) break;
            slug = $"{slug}-{word}";
        }
        return slug;
    }
}
