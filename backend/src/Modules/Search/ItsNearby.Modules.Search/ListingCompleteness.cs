namespace ItsNearby.Modules.Search;

/// <summary>
/// How much of a listing is filled in, from 0 to 1: the document's quality score, half of f_quality beside the rating
/// (01 §3.6; ST-119). Only what an owner may leave out counts, one equal share each: what publishing requires (a
/// phone, a place) tells no two listings apart. Photos join when listings have them. Never a plan or payment (D010).
/// </summary>
public static class ListingCompleteness
{
    /// <summary>A place found from the typed address is not exact until the owner confirms it (ADR-13).</summary>
    public static float OfBranch(bool hasDescription, bool hasHours, bool hasExactPlace) =>
        ShareOf(hasDescription, hasHours, hasExactPlace);

    /// <summary>
    /// The item's own facts only: with its shop's in it, every change of the shop's hours would rewrite all its items.
    /// </summary>
    public static float OfOffer(bool hasDescription, bool hasDetails, bool hasPrice) =>
        ShareOf(hasDescription, hasDetails, hasPrice);

    private static float ShareOf(params bool[] filledIn) =>
        (float)filledIn.Count(isFilledIn => isFilledIn) / filledIn.Length;
}
