namespace ItsNearby.Modules.Search;

/// <summary>
/// The match feature (07 §4.5 f_match: "exact identifier/brand/model > name/attribute > category match"), from 0 to 1.
/// A document's match is the best of: every keyword in its title, brand or model (<see cref="Title"/>); every keyword
/// anywhere in its text (<see cref="Text"/>); its title resembling every keyword (the least trigram word similarity ×
/// <see cref="SimilarScale"/>); one of the query's categories (category confidence × <see cref="CategoryScale"/>).
/// A search with nothing to match (a category browse) gives every document <see cref="Browse"/>.
/// </summary>
public sealed class SearchMatchScores
{
    /// <summary>
    /// An offer found by the query's brand and model (07 SR-4): above <see cref="Title"/>, as 01 §3.6 ranks an exact
    /// identifier above a name ("Regulator for Havells HS1200" no longer ties the HS-1200; ST-060 design §23.14
    /// item 7).
    /// </summary>
    public double Identity { get; set; } = 1.0;

    public double Title { get; set; } = 0.95;
    public double Text { get; set; } = 0.8;
    public double SimilarScale { get; set; } = 0.8;
    public double CategoryScale { get; set; } = 0.8;
    public double Browse { get; set; } = 1.0;

    internal void EnsureValid()
    {
        SearchOptions.RequireFractions(nameof(SearchOptions.Match), (nameof(Identity), Identity),
            (nameof(Title), Title), (nameof(Text), Text), (nameof(SimilarScale), SimilarScale),
            (nameof(CategoryScale), CategoryScale), (nameof(Browse), Browse));
        SearchOptions.Require(Identity > Title, $"{nameof(SearchOptions.Match)}:{nameof(Identity)}",
            "must be greater than Title");
    }
}
