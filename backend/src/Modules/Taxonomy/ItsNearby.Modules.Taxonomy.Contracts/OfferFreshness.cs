namespace ItsNearby.Modules.Taxonomy.Contracts;

/// <summary>
/// A fact's freshness (01 §5.4, CAT-06, 07 SD-6; ST-060 design §7, DEC-052 item 1). Public answers use only
/// <see cref="Fresh"/>, <see cref="Aging"/> and <see cref="Stale"/>; a provider also sees <see cref="Unknown"/> and
/// <see cref="Expired"/>.
/// </summary>
public enum OfferFreshnessState
{
    /// <summary>Confirmed within the window.</summary>
    Fresh,

    /// <summary>Up to twice the window: "Confirmed 9 days ago — may have changed".</summary>
    Aging,

    /// <summary>Older than twice the window, or the business isn't MANAGED: never shown as current.</summary>
    Stale,

    /// <summary>Never confirmed (or confirmed before the business's current management began, S-9).</summary>
    Unknown,

    /// <summary>The offer's <c>valid_until</c> has passed.</summary>
    Expired
}

/// <summary>What a fact's freshness is computed from, besides the moment it is read.</summary>
/// <param name="ConfirmedAt">When the fact was last confirmed; null when never.</param>
/// <param name="Window">How long it stays fresh (<see cref="CategoryFreshness"/>).</param>
/// <param name="IsManaged">Whether the business is MANAGED (01 §5.4 "or unmanaged" is stale).</param>
/// <param name="ManagedSince">
/// When the business's current management began (S-9): an earlier confirmation was made by someone else and counts
/// as none. Null when unknown, and then every confirmation counts.
/// </param>
/// <param name="ValidUntil">The offer's end; past it, every fact reads <see
/// cref="OfferFreshnessState.Expired"/>.</param>
public sealed record FreshnessFact(DateTimeOffset? ConfirmedAt, TimeSpan Window, bool IsManaged,
    DateTimeOffset? ManagedSince = null, DateTimeOffset? ValidUntil = null);

/// <summary>
/// The one freshness rule (ST-060 design §7, B-6): computed at read time and never stored (SM-05), shared by search's
/// cards and ranking and by Catalog's answers. It lives here, beside <see cref="CategoryFreshness"/>, whose windows it
/// reads. Search's in-stock filter states the FRESH rule a second time, in SQL (<c>SearchSql.PassesFilters</c>); a
/// test pins that both agree at the window's exact end (A-14).
/// </summary>
public static class OfferFreshness
{
    public const string FreshLabel = "FRESH";
    public const string AgingLabel = "AGING";
    public const string StaleLabel = "STALE";
    public const string UnknownLabel = "UNKNOWN";
    public const string ExpiredLabel = "EXPIRED";

    /// <summary>The state a provider sees: all five (owner Q1).</summary>
    public static OfferFreshnessState StateOf(FreshnessFact fact, DateTimeOffset at)
    {
        if (fact.ValidUntil is { } validUntil && validUntil <= at) return OfferFreshnessState.Expired;
        if (!fact.IsManaged) return OfferFreshnessState.Stale;
        if (fact.ConfirmedAt is not { } confirmedAt) return OfferFreshnessState.Unknown;
        if (fact.ManagedSince is { } managedSince && confirmedAt < managedSince) return OfferFreshnessState.Unknown;
        var age = at - confirmedAt;
        return age <= fact.Window ? OfferFreshnessState.Fresh
            : age <= fact.Window * 2 ? OfferFreshnessState.Aging
            : OfferFreshnessState.Stale;
    }

    /// <summary>
    /// The state the public sees (owner Q1): UNKNOWN reads STALE ("Not recently confirmed"). An expired offer is never
    /// listed publicly; were one read, it would be STALE too.
    /// </summary>
    public static OfferFreshnessState PublicStateOf(FreshnessFact fact, DateTimeOffset at) =>
        StateOf(fact, at) switch
        {
            OfferFreshnessState.Fresh => OfferFreshnessState.Fresh,
            OfferFreshnessState.Aging => OfferFreshnessState.Aging,
            _ => OfferFreshnessState.Stale
        };

    /// <summary>The API's label of a state.</summary>
    public static string LabelOf(OfferFreshnessState state) => state switch
    {
        OfferFreshnessState.Fresh => FreshLabel,
        OfferFreshnessState.Aging => AgingLabel,
        OfferFreshnessState.Unknown => UnknownLabel,
        OfferFreshnessState.Expired => ExpiredLabel,
        _ => StaleLabel
    };
}
