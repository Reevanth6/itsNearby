namespace ItsNearby.Modules.Provider;

/// <summary>
/// The last day to send a claim in, to reply or to appeal (SM-02, PROV-03.2, DEC-099; BUG-046). A page names it as a
/// day, so all of that day in India is the person's: the window ends with the day, not at the hour it began. Read on
/// the database's clock.
/// </summary>
internal static class ClaimLastDay
{
    private const string TodaySql = "date_trunc('day', now() AT TIME ZONE 'Asia/Kolkata')";

    /// <summary>What began before this moment has had its last day, <c>@days</c> later.</summary>
    public const string OverSinceSql =
        $"(({TodaySql} - make_interval(days => @days)) AT TIME ZONE 'Asia/Kolkata')";

    /// <summary>
    /// A rejection from before this moment can't be appealed any more, <c>@appealWindowDays</c> later.
    /// </summary>
    public const string AppealsOverSinceSql =
        $"(({TodaySql} - make_interval(days => @appealWindowDays)) AT TIME ZONE 'Asia/Kolkata')";
}
