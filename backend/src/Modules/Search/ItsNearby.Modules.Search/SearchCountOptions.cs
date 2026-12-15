namespace ItsNearby.Modules.Search;

/// <summary>
/// The zero-result log and its admin report (DEC-020 part 4; build defaults, provisional): a search from a device
/// origin is counted in the nearest locality within <see cref="MaxLocalityDistanceKm"/>; the report covers the last
/// <see cref="ReportDefaultDays"/> days unless asked, at most <see cref="ReportMaxDays"/> (the log keeps 90), and
/// lists <see cref="ReportDefaultLimit"/> queries unless asked, at most <see cref="ReportMaxLimit"/>.
/// </summary>
public sealed class SearchZeroResultOptions
{
    public double MaxLocalityDistanceKm { get; set; } = 5;
    public int ReportDefaultDays { get; set; } = 7;
    public int ReportMaxDays { get; set; } = 90;
    public int ReportDefaultLimit { get; set; } = 50;
    public int ReportMaxLimit { get; set; } = 200;

    /// <summary>
    /// DEC-026 item 11, ANA-01.2's k: a row counted fewer times in the range is shown without its locality.
    /// </summary>
    public int ReportMinimumCount { get; set; } = 10;

    /// <summary>
    /// ST-037 security review S-1, ANA-01.2: a shorter range shows no locality, so that two ranges a day apart can't
    /// be compared to date one search in one area.
    /// </summary>
    public int ReportMinimumDaysForLocalities { get; set; } = 7;

    internal void EnsureValid()
    {
        const string group = nameof(SearchOptions.ZeroResults);
        SearchOptions.Require(MaxLocalityDistanceKm > 0, $"{group}:{nameof(MaxLocalityDistanceKm)}",
            "must be greater than 0");
        SearchOptions.Require(ReportDefaultDays > 0 && ReportDefaultDays <= ReportMaxDays,
            $"{group}:{nameof(ReportDefaultDays)}", "must be from 1 to ReportMaxDays");
        SearchOptions.Require(ReportDefaultLimit > 0 && ReportDefaultLimit <= ReportMaxLimit,
            $"{group}:{nameof(ReportDefaultLimit)}", "must be from 1 to ReportMaxLimit");
        SearchOptions.Require(ReportMinimumCount > 0, $"{group}:{nameof(ReportMinimumCount)}",
            "must be greater than 0");
        SearchOptions.Require(ReportMinimumDaysForLocalities > 0 && ReportMinimumDaysForLocalities <= ReportMaxDays,
            $"{group}:{nameof(ReportMinimumDaysForLocalities)}", "must be from 1 to ReportMaxDays");
    }
}

/// <summary>
/// ST-037 (DEC-027 item 2, design note option B): counting the catalog names people search for. An address counts once
/// a day per name and locality, checked in each replica's memory: at most <see cref="MaxAddressesPerDay"/> of them a
/// day (50 to 70 bytes each), after which every search counts.
/// </summary>
public sealed class SearchedNameOptions
{
    /// <summary>PROVISIONAL (architect review, finding 3): about 25 to 35 MB per replica at the cap.</summary>
    public int MaxAddressesPerDay { get; set; } = 500_000;

    internal void EnsureValid() =>
        SearchOptions.Require(MaxAddressesPerDay > 0,
            $"{nameof(SearchOptions.SearchedNames)}:{nameof(MaxAddressesPerDay)}", "must be greater than 0");
}
