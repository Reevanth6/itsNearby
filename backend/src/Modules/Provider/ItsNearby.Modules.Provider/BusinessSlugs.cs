using System.Text;

namespace ItsNearby.Modules.Provider;

/// <summary>A business's address on our site: its name in ASCII, then the end of its id: no two are alike.</summary>
public static class BusinessSlugs
{
    private const int MaximumStemLength = 60;

    public static string Of(string name, Guid id)
    {
        var words = new StringBuilder();
        foreach (var character in name.ToLowerInvariant())
            words.Append(char.IsAsciiLetterOrDigit(character) ? character : '-');
        var stem = string.Join('-', words.ToString().Split('-', StringSplitOptions.RemoveEmptyEntries));
        stem = stem.Length == 0 ? "business" : stem[..Math.Min(stem.Length, MaximumStemLength)].TrimEnd('-');
        return $"{stem}-{id.ToString("N")[^8..]}";
    }
}
