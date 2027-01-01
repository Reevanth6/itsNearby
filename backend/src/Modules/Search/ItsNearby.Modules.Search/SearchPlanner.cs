using System.Text.RegularExpressions;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Search;

/// <summary>
/// Turns the query's interpretation (ST-031) and the request into what retrieval looks for (01 §3.2 steps 9–10): the
/// keywords with every form that may match a document, the categories the query names with the categories below
/// them, and the filters.
/// </summary>
internal static partial class SearchPlanner
{
    public static SearchPlan PlanOf(QueryInterpretation? interpretation, SearchQuery query, SearchPoint origin,
        QueryVocabulary vocabulary, DateTimeOffset now)
    {
        var keywords = KeywordsOf(interpretation);
        return new SearchPlan
        {
            OriginLat = origin.Lat,
            OriginLon = origin.Lon,
            Keywords = keywords.Select(FormsOf).ToList(),
            TypedKeywords = keywords.Select(keyword => keyword.Text).ToList(),
            Categories = CategoriesOf(interpretation, vocabulary),
            OtherKeywords = OtherKeywordsOf(interpretation, keywords).Select(FormsOf).ToList(),
            FilterCategoryIds = FilterCategoriesOf(interpretation, query, vocabulary),
            Filters = query.Filters,
            StockWindows = vocabulary.StockWindows,
            DefaultStockWindow = vocabulary.Source.DefaultFreshness.StockFreshFor,
            Now = now,
            ModelPrefixes = (interpretation?.ModelKeys ?? []).Select(PrefixPatternOf).ToList(),
            AsksForShop = AsksForShop(interpretation, query),
            IsProductSearch = IsProductSearch(interpretation, query, vocabulary),
            ComparesPrices = query.Sort == SearchSort.PriceLow
        };
    }

    /// <summary>
    /// DEC-110. "Havells dealer" and "Samsung showroom" name what is wanted, so its offers stay first (D002); and the
    /// lowest price is an offer's.
    /// </summary>
    private static bool AsksForShop(QueryInterpretation? interpretation, SearchQuery query) =>
        interpretation is { AsksForShop: true, Brand: null } && query.Sort != SearchSort.PriceLow;

    /// <summary>
    /// The visitor's category; else, for a rental, the categories that rent the item out (ST-113 design §4): "bike"
    /// also names every bike mechanic.
    /// </summary>
    private static IReadOnlyList<Guid> FilterCategoriesOf(QueryInterpretation? interpretation, SearchQuery query,
        QueryVocabulary vocabulary)
    {
        if (query.Filters.CategoryId is { } categoryId) return vocabulary.CategoryTreeOf(categoryId);
        return interpretation?.Rental is null
            ? []
            : interpretation.Categories.SelectMany(category => vocabulary.CategoryTreeOf(category.Id)).Distinct()
                .ToList();
    }

    /// <summary>
    /// B-8: a key as a <c>LIKE ... ESCAPE '\'</c> prefix. Compaction leaves no <c>\</c>, <c>%</c> or <c>_</c> in a
    /// key, so the escapes are defence in depth; the key ends with <c>|</c>, so <c>hs1200</c> never matches
    /// <c>hs12000</c>.
    /// </summary>
    internal static string PrefixPatternOf(string key) =>
        key.Replace(@"\", @"\\", StringComparison.Ordinal)
            .Replace("%", @"\%", StringComparison.Ordinal)
            .Replace("_", @"\_", StringComparison.Ordinal) + "%";

    /// <summary>
    /// A product is searched (so a branch matching only by category "may sell" it, 01 §3.3): the query's intent is
    /// PRODUCT, or the category browsed is a product category.
    /// </summary>
    public static bool IsProductSearch(QueryInterpretation? interpretation, SearchQuery query,
        QueryVocabulary vocabulary) =>
        interpretation is not null
            ? interpretation.Intent == QueryIntent.Product
            : query.Filters.CategoryId is { } categoryId
              && vocabulary.CategoriesById.TryGetValue(categoryId, out var category)
              && category.Kind == CategoryKinds.Product;

    /// <summary>
    /// The keywords a document must match. A place only offered ("plumber near whitfield", SRCH-03.2) leaves its
    /// words as keywords, so nothing typed is lost, but not its marker: "near" or "hatra" as a required word would
    /// make every document miss (ST-031 review).
    /// </summary>
    private static IReadOnlyList<QueryKeyword> KeywordsOf(QueryInterpretation? interpretation)
    {
        if (interpretation is null) return [];
        if (interpretation.LocationSuggestion is null) return interpretation.Keywords;
        return interpretation.Keywords.Where(keyword => !PlaceFinder.IsMarker(keyword.Text)).ToList();
    }

    /// <summary>
    /// The keywords with a word that named no category (<see cref="InterpretedCategory.MatchedText"/>); none when the
    /// query names no category at all.
    /// </summary>
    private static IReadOnlyList<QueryKeyword> OtherKeywordsOf(QueryInterpretation? interpretation,
        IReadOnlyList<QueryKeyword> keywords)
    {
        var namingWords = (interpretation?.Categories ?? [])
            .SelectMany(category => category.MatchedText.Split(' ')).ToHashSet(StringComparer.Ordinal);
        return namingWords.Count == 0
            ? []
            : keywords.Where(keyword => !keyword.Text.Split(' ').All(namingWords.Contains)).ToList();
    }

    /// <summary>
    /// A keyword's forms: itself and its alternatives (joined/split, synonyms, the other script), and for a number
    /// joined to its unit the two written apart too, since documents aren't normalised that way ("1200mm" also finds
    /// "1200 mm"; ST-031 review). Each form is matched as a phrase.
    /// </summary>
    public static IReadOnlyList<string> FormsOf(QueryKeyword keyword)
    {
        var forms = new List<string> { keyword.Text };
        forms.AddRange(keyword.Alternatives);
        var unit = NumberWithUnit().Match(keyword.Text);
        if (unit.Success) forms.Add($"{unit.Groups["number"].Value} {unit.Groups["unit"].Value}");
        return forms.Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// The applied categories, each with its tree: a document filed under a category below one the query names
    /// matches with that category's confidence; where trees overlap, the best confidence counts.
    /// </summary>
    private static IReadOnlyList<PlannedCategory> CategoriesOf(QueryInterpretation? interpretation,
        QueryVocabulary vocabulary) =>
        (interpretation?.Categories ?? [])
            .SelectMany(category => vocabulary.CategoryTreeOf(category.Id)
                .Select(id => new PlannedCategory(id, category.Confidence)))
            .GroupBy(category => category.Id)
            .Select(same => same.OrderByDescending(category => category.Confidence).First())
            .ToList();

    [GeneratedRegex(@"^(?<number>\d+(?:\.\d+)?)(?<unit>\p{L}+)$")]
    private static partial Regex NumberWithUnit();
}
