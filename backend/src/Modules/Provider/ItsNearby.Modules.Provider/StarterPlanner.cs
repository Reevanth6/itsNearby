namespace ItsNearby.Modules.Provider;

/// <summary>
/// What we hold of a place now: its row in <c>provider.starter_places</c> with its listing, if it has one.
/// </summary>
public sealed record StarterRow(MapPlaceId Id, string Outcome, string? Rule, StarterStanding? Standing);

/// <summary>
/// A listing that stands: what it shows, which fields staff corrected, and whether anybody claims it.
/// <paramref name="IsClaimed"/>: somebody manages it, or did; then no read touches it again.
/// <paramref name="IsWithStaff"/>: a claim on it is open, or it is suspended; then no read changes, ends or
/// replaces it.
/// </summary>
public sealed record StarterStanding(Guid BusinessId, StarterListing Listing, Guid? LocalityId,
    IReadOnlySet<string> CorrectedFields, bool IsClaimed, bool IsWithStaff);

/// <summary>The values of <c>starter_places.corrected_fields</c>.</summary>
public static class StarterFields
{
    public const string Name = "NAME";
    public const string Category = "CATEGORY";
    public const string Street = "STREET";
    public const string Point = "POINT";
}

/// <summary>The values of <c>starter_places.outcome</c>.</summary>
public static class StarterOutcomes
{
    public const string Taken = "TAKEN";
    public const string LeftOut = "LEFT_OUT";
    public const string Gone = "GONE";
}

/// <summary>What a read does with one place.</summary>
public enum StarterAction
{
    /// <summary>A new listing.</summary>
    Add,

    /// <summary>The listing stands and shows something new.</summary>
    Change,

    /// <summary>The listing stands as it is.</summary>
    Keep,

    /// <summary>The listing ends: a rule now applies, or the map no longer has the place.</summary>
    End,

    /// <summary>No listing, by a rule.</summary>
    LeaveOut,

    /// <summary>Nothing is kept of the place: staff removed it, or it had no listing and left the map.</summary>
    Forget,

    /// <summary>A rule applies, but the listing is being claimed or is suspended: staff decide.</summary>
    AskStaff,

    /// <summary>Claimed: not ours to change.</summary>
    LeaveAlone
}

/// <summary>
/// One place's step. <paramref name="Listing"/> and <paramref name="LocalityId"/> are what it will show; the rule is
/// why it has none.
/// </summary>
public sealed record StarterStep(StarterAction Action, MapPlaceId Id, StarterRow? Row = null,
    StarterListing? Listing = null, Guid? LocalityId = null, string? Rule = null);

/// <summary>What a plan is made from: the judged places, and everything we hold that they meet.</summary>
public sealed record StarterPlanInput(
    IReadOnlyList<(MapPlaceId Id, StarterVerdict Verdict)> Places,
    IReadOnlyDictionary<MapPlaceId, Guid> LocalityByPlace,
    IReadOnlyList<StarterRow> Rows,
    StarterCatalog Catalog,
    StarterRemovedPlaces Removed,
    StarterDoubles Doubles);

/// <summary>
/// Turns a judged map file into steps (ST-083 design §9.3, §9.4), without touching the database. Running the same file
/// twice gives no change the second time, which is also how a run that stopped goes on.
/// </summary>
public static class StarterPlanner
{
    /// <summary>
    /// The steps in the order they are written. What stands comes first, so that a second entry for the same shop is
    /// the double and not the listing people know; what left the map comes last, once every place was met.
    /// </summary>
    public static IReadOnlyList<StarterStep> Plan(StarterPlanInput input)
    {
        var rows = input.Rows.ToDictionary(row => row.Id);
        var places = input.Places.OrderBy(place => rows.GetValueOrDefault(place.Id)?.Standing is null)
            .ThenBy(place => place.Id).ToList();
        var inFile = places.Select(place => place.Id).ToHashSet();
        var leftTheMap = input.Rows.Where(row => !inFile.Contains(row.Id)).OrderBy(row => row.Id).ToList();
        // One that staff decide about stands on, so the same shop under a new id is its double.
        foreach (var standing in leftTheMap.Select(row => row.Standing).OfType<StarterStanding>())
            if (standing.IsWithStaff) input.Doubles.Add(standing.Listing);
        return
        [
            .. places.Select(place => StepOf(input, place.Id, place.Verdict, rows.GetValueOrDefault(place.Id))),
            .. leftTheMap.Select(GoneFromMap)
        ];
    }

    private static StarterStep StepOf(StarterPlanInput input, MapPlaceId id, StarterVerdict verdict, StarterRow? row)
    {
        var standing = row?.Standing;
        if (standing?.IsClaimed == true) return new StarterStep(StarterAction.LeaveAlone, id, row);
        // Only a place without a listing is forgotten: no read would meet a listing again whose row is gone.
        if (input.Removed.Has(id))
            return standing is null
                ? new StarterStep(StarterAction.Forget, id, row)
                : WithoutListing(input, id, StarterRules.Removed, row);
        if (verdict.Listing is not { } listing) return WithoutListing(input, id, verdict.Rule!, row);

        var shown = standing is null ? listing : WithCorrections(listing, standing);
        if (RuleAgainst(input, id, shown, standing) is { } rule) return WithoutListing(input, id, rule, row);
        // No row of its own for a place that staff removed: its id would lead back to the name.
        if (standing is null && input.Removed.Has(shown)) return new StarterStep(StarterAction.Forget, id, row);
        input.Doubles.Add(shown);
        return WithListing(id, shown, LocalityOf(input, id, standing), row);
    }

    /// <summary>The rules that need more than the place: the region, a corrected category, a double.</summary>
    private static string? RuleAgainst(StarterPlanInput input, MapPlaceId id, StarterListing shown,
        StarterStanding? standing)
    {
        if (!input.LocalityByPlace.ContainsKey(id)) return StarterRules.OutsideRegion;
        if (standing?.CorrectedFields.Contains(StarterFields.Category) == true
            && !input.Catalog.IsOpen(shown.CategoryId)) return StarterRules.ClosedCategory;
        return input.Doubles.Has(shown) ? StarterRules.Double : null;
    }

    private static StarterStep WithListing(MapPlaceId id, StarterListing shown, Guid? localityId, StarterRow? row)
    {
        var action = row?.Standing is not { } standing ? StarterAction.Add
            : IsSame(standing, shown, localityId) ? StarterAction.Keep
            : StarterAction.Change;
        return new StarterStep(action, id, row, shown, localityId);
    }

    private static StarterStep WithoutListing(StarterPlanInput input, MapPlaceId id, string rule, StarterRow? row)
    {
        if (row?.Standing is not { } standing) return new StarterStep(StarterAction.LeaveOut, id, row, Rule: rule);
        if (!standing.IsWithStaff) return new StarterStep(StarterAction.End, id, row, Rule: rule);
        input.Doubles.Add(standing.Listing); // it stands until staff decide
        return new StarterStep(StarterAction.AskStaff, id, row, Rule: rule);
    }

    private static StarterStep GoneFromMap(StarterRow row) => row.Standing switch
    {
        null => new StarterStep(StarterAction.Forget, row.Id, row),
        { IsClaimed: true } => new StarterStep(StarterAction.LeaveAlone, row.Id, row),
        { IsWithStaff: true } => new StarterStep(StarterAction.AskStaff, row.Id, row, Rule: StarterRules.LeftTheMap),
        _ => new StarterStep(StarterAction.End, row.Id, row, Rule: StarterRules.LeftTheMap)
    };

    /// <summary>
    /// What the map says now, with what staff corrected left as it stands, and all of it while they decide about the
    /// listing.
    /// </summary>
    private static StarterListing WithCorrections(StarterListing listing, StarterStanding standing)
    {
        if (standing.IsWithStaff) return standing.Listing;
        var (kept, corrected) = (standing.Listing, standing.CorrectedFields);
        if (corrected.Contains(StarterFields.Name))
            listing = listing with
            {
                Name = kept.Name,
                NameKn = kept.NameKn,
                NameKeys = [.. listing.NameKeys.Union(kept.NameKeys, StringComparer.Ordinal)]
            };
        if (corrected.Contains(StarterFields.Category)) listing = listing with { CategoryId = kept.CategoryId };
        if (corrected.Contains(StarterFields.Street)) listing = listing with { Street = kept.Street };
        return corrected.Contains(StarterFields.Point) ? listing with { Lat = kept.Lat, Lon = kept.Lon } : listing;
    }

    /// <summary>
    /// A published listing always has an area: where staff's own point has none, the map's point gives it.
    /// </summary>
    private static Guid? LocalityOf(StarterPlanInput input, MapPlaceId id, StarterStanding? standing)
    {
        if (standing is { IsWithStaff: true }) return standing.LocalityId;
        var isCorrected = standing?.CorrectedFields.Contains(StarterFields.Point) == true;
        return isCorrected && standing!.LocalityId is { } corrected ? corrected : input.LocalityByPlace[id];
    }

    private static bool IsSame(StarterStanding standing, StarterListing shown, Guid? localityId)
    {
        var listing = standing.Listing;
        return listing.Name == shown.Name && listing.NameKn == shown.NameKn && listing.Street == shown.Street
               && listing.CategoryId == shown.CategoryId && listing.Lat.Equals(shown.Lat)
               && listing.Lon.Equals(shown.Lon) && Nullable.Equals(standing.LocalityId, localityId);
    }
}

/// <summary>
/// The shops a new place may be a second entry of (rule 8): the same name within <see cref="NearMetres"/> of one that
/// joined, or of one this read already met; or the name of one that joined without showing where it is.
/// </summary>
public sealed class StarterDoubles
{
    public const double NearMetres = 60;
    private const double MetresPerDegree = 111_320;

    private readonly Dictionary<string, List<(double Lat, double Lon)>> _pointsByName = new(StringComparer.Ordinal);
    private readonly HashSet<string> _namesAnywhere = new(StringComparer.Ordinal);

    public void Add(StarterListing listing) => Add(listing.NameKeys, listing.Lat, listing.Lon);

    public void Add(IEnumerable<string> nameKeys, double lat, double lon)
    {
        foreach (var key in nameKeys)
        {
            if (!_pointsByName.TryGetValue(key, out var points)) _pointsByName[key] = points = [];
            points.Add((lat, lon));
        }
    }

    /// <summary>A shop that doesn't say where it is: its name counts in the whole city.</summary>
    public void AddAnywhere(IEnumerable<string> nameKeys) => _namesAnywhere.UnionWith(nameKeys);

    public bool Has(StarterListing listing) => listing.NameKeys.Any(key => _namesAnywhere.Contains(key)
        || (_pointsByName.TryGetValue(key, out var points)
            && points.Any(point => MetresBetween(point, (listing.Lat, listing.Lon)) <= NearMetres)));

    /// <summary>Flat-earth distance: exact to a few centimetres over 60 m.</summary>
    private static double MetresBetween((double Lat, double Lon) one, (double Lat, double Lon) other)
    {
        var north = (one.Lat - other.Lat) * MetresPerDegree;
        var east = (one.Lon - other.Lon) * MetresPerDegree * Math.Cos(one.Lat * Math.PI / 180);
        return Math.Sqrt((north * north) + (east * east));
    }
}
