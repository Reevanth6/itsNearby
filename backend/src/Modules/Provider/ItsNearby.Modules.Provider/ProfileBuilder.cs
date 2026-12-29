using System.Globalization;
using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// Builds the public profiles (API-21.1, API-21.4) from their rows, Taxonomy's names and the time. Pure: the
/// rules of 01 §4.4-4.7 live here and in <see cref="OpeningHours"/>, tested without a database.
/// </summary>
public static class ProfileBuilder
{
    /// <summary>A service area's summary names this many localities, then "…".</summary>
    public const int SummaryLocalityCount = 3;

    private const double MetresPerKm = 1000;
    private static readonly IReadOnlyList<int> NoRatings = [0, 0, 0, 0, 0];

    public static PublicBranchDto Branch(BranchProfileRows rows, SearchVocabulary vocabulary, string locale,
        DateTimeOffset now, IReadOnlyList<OfferCard> offersPreview)
    {
        var branch = rows.Branch;
        var hasServiceArea = branch.LocationType != LocationTypes.Storefront;
        var location = PublicLocationOf(branch);
        var categories = Categories(rows.Categories, vocabulary);
        var isStay = categories.Count > 0
                     && vocabulary.Categories.Any(category => category.Id == categories[0].Id && category.IsStay);
        // ST-114: a PG's areas are where people who search find it. What it says of itself is the locality it is in.
        var areas = isStay ? [] : rows.ServiceAreas;
        return new PublicBranchDto(branch.BranchId, branch.BusinessId, branch.Slug, branch.Name, branch.NameKn,
            branch.BusinessName, branch.BusinessNameKn, branch.Description, categories,
            branch.LocationType, location,
            hasServiceArea ? ServiceArea(branch, areas, vocabulary, locale) : null,
            Contacts(rows.Contacts), rows.Contacts is null ? ContactAccess.SignInRequired : ContactAccess.Available,
            rows.HasPhone,
            DirectionsAvailable: rows.Contacts is not null && location is not null,
            Hours(rows.WeeklyHours, rows.SpecialHours, branch.OperationalStatus, now),
            IsClosed(branch.OperationalStatus) ? null : LiveStatus(rows.LiveStatus, branch.ManagementStatus, now),
            branch.VerificationStatus == VerificationStatuses.Verified, Utc(branch.VerifiedAt),
            branch.ManagementStatus, branch.OperationalStatus,
            branch.ManagementStatus == ManagementStatuses.Unmanaged
                ? new StaleDataNotice(Utc(branch.DataStaleSince))
                : null,
            new RatingSummary(null, 0, NoRatings), [], offersPreview, LastUpdatedAt(rows))
        {
            IsStay = isStay,
            HasWebsite = branch.Website is not null,
            Website = rows.Contacts is null ? null : branch.Website
        };
    }

    /// <summary>
    /// LOC-05: a storefront's or hybrid's point and address, never a service-area provider's. A published one always
    /// has a point (ck_point_by_type); a draft in the preview (ST-053 design §14) may have none yet, and then shows no
    /// location and no Directions.
    /// </summary>
    private static PublicLocation? PublicLocationOf(PublicBranchRow branch) =>
        branch.LocationType != LocationTypes.ServiceAreaOnly && branch is { Lat: { } lat, Lon: { } lon }
            ? new PublicLocation(lat, lon, branch.PublicAddressText, branch.IsLocationApproximate)
            : null;

    /// <summary>
    /// API-21.0: none for the guest variant. For a signed-in caller, whatever the operational status (DEC-034).
    /// </summary>
    private static IReadOnlyList<PublicContact> Contacts(IReadOnlyList<ContactRow>? contacts) =>
        contacts?.Select(contact => new PublicContact(contact.Kind, contact.Value, contact.IsPrimary)).ToList() ?? [];

    public static PublicBusinessDto Business(BusinessProfileRows rows, SearchVocabulary vocabulary, string locale,
        DateTimeOffset now)
    {
        var business = rows.Business;
        var isClosed = IsClosed(business.OperationalStatus);
        var weeklyByBranch = rows.WeeklyHours.ToLookup(row => row.BranchId, row => row.ToInterval());
        var specialByBranch = rows.SpecialHours.ToLookup(row => row.BranchId, row => row.ToSpecialDay());
        var branches = rows.Branches.Select(branch => new PublicBranchSummary(branch.Id, branch.Name,
                branch.LocationType, LocalityName(branch.LocalityId, vocabulary, locale),
                new OpeningHours(weeklyByBranch[branch.Id].ToList(), specialByBranch[branch.Id].ToList())
                    .StateAt(now, isClosed).IsOpenNow))
            .ToList();
        return new PublicBusinessDto(business.Id, business.Name, business.NameKn,
            Categories(rows.Categories, vocabulary), branches,
            business.VerificationStatus == VerificationStatuses.Verified);
    }

    /// <summary>
    /// The business's categories that are still visible in the taxonomy, primary first, then in the taxonomy's
    /// order.
    /// </summary>
    private static List<PublicCategory> Categories(IReadOnlyList<BusinessCategoryRow> links,
        SearchVocabulary vocabulary)
    {
        var primaryIds = links.Where(link => link.IsPrimary).Select(link => link.CategoryId).ToHashSet();
        var linkedIds = links.Select(link => link.CategoryId).ToHashSet();
        return vocabulary.Categories.Where(category => linkedIds.Contains(category.Id))
            .OrderByDescending(category => primaryIds.Contains(category.Id))
            .Select(category => new PublicCategory(category.Id, category.NameEn, category.NameKn))
            .ToList();
    }

    /// <summary>
    /// LOC-05: the localities a provider covers (else the branch's own locality) and the widest radius in whole
    /// km; the smallest radius 03 allows, 500 m, reads as 1 km. Never the coverage or its centre.
    /// </summary>
    private static PublicServiceArea ServiceArea(PublicBranchRow branch, IReadOnlyList<ServiceAreaRow> areas,
        SearchVocabulary vocabulary, string locale)
    {
        var localityIds = areas.SelectMany(area => area.LocalityIds ?? []).Distinct().ToList();
        if (localityIds.Count == 0 && branch.LocalityId is { } ownLocalityId) localityIds.Add(ownLocalityId);

        var names = localityIds.Select(id => LocalityName(id, vocabulary, locale)).OfType<string>().ToList();
        var summary = string.Join(", ", names.Take(SummaryLocalityCount))
            + (names.Count > SummaryLocalityCount ? "…" : "");
        var widestRadiusM = areas.Max(area => area.RadiusM);
        int? radiusKm = widestRadiusM is { } radiusM
            ? (int)Math.Round(radiusM / MetresPerKm, MidpointRounding.AwayFromZero)
            : null;
        return new PublicServiceArea(summary, names, radiusKm);
    }

    internal static string? LocalityName(Guid? localityId, SearchVocabulary vocabulary, string locale)
    {
        if (localityId is not { } id) return null;
        var locality = vocabulary.Localities.FirstOrDefault(candidate => candidate.Id == id);
        if (locality is null) return null;
        return locale == "kn" ? locality.NameKn ?? locality.NameEn : locality.NameEn;
    }

    private static PublicHours Hours(IReadOnlyList<WeeklyHoursRow> weekly, IReadOnlyList<SpecialHoursRow> special,
        string operationalStatus, DateTimeOffset now)
    {
        var state = new OpeningHours(weekly.Select(row => row.ToInterval()).ToList(),
                special.Select(row => row.ToSpecialDay()).ToList())
            .StateAt(now, IsClosed(operationalStatus));
        var today = OpeningHours.LocalDate(now);
        var regular = weekly.Select(row => new PublicWeeklyHours(row.ScheduleKind, row.DayOfWeek,
            HoursText(row.OpensAt), HoursText(row.ClosesAt))).ToList();
        // The store also reads yesterday's rows (its overnight hours); the list starts today.
        var upcoming = special.Where(row => row.DateTo >= today)
            .Select(row => new PublicSpecialHours(row.DateFrom, row.DateTo, row.Kind,
                OptionalHoursText(row.OpensAt), OptionalHoursText(row.ClosesAt), row.Note))
            .ToList();
        var nextChange = state.NextChange is { } change ? new PublicHoursChange(change.At, change.IsOpenAfter) : null;
        return new PublicHours(regular, upcoming, state.IsOpenNow, nextChange);
    }

    /// <summary>
    /// 01 §4.7, D037: the provider's last status, current until it expires; never shown for a listing nobody
    /// manages, nor for a closed business (01 §4.6: closed comes first; the caller leaves it out).
    /// </summary>
    public static PublicLiveStatus? LiveStatus(LiveStatusRow? row, string managementStatus, DateTimeOffset now)
    {
        if (row is null || managementStatus != ManagementStatuses.Managed) return null;
        var expiresAt = Utc(row.ExpiresAt);
        return new PublicLiveStatus(row.Status, expiresAt > now, Utc(row.SetAt), expiresAt);
    }

    /// <summary>The latest change the reader sees: business, branch, hours, special hours, live status.</summary>
    private static DateTimeOffset LastUpdatedAt(BranchProfileRows rows)
    {
        var changes = new List<DateTime> { rows.Branch.UpdatedAt };
        changes.AddRange(rows.WeeklyHours.Select(row => row.UpdatedAt));
        changes.AddRange(rows.SpecialHours.Select(row => row.UpdatedAt));
        if (rows.LiveStatus is { } liveStatus) changes.Add(liveStatus.SetAt);
        return Utc(changes.Max());
    }

    internal static bool IsClosed(string operationalStatus) =>
        operationalStatus is OperationalStatuses.TemporarilyClosed or OperationalStatuses.PermanentlyClosed;

    /// <summary>"HH:mm"; a whole day reads "24:00", the end of the day (01 §4.6).</summary>
    internal static string HoursText(TimeSpan time) =>
        string.Create(CultureInfo.InvariantCulture, $"{(int)time.TotalHours:D2}:{time.Minutes:D2}");

    private static string? OptionalHoursText(TimeSpan? time) => time is { } value ? HoursText(value) : null;

    internal static DateTimeOffset Utc(DateTime timestamp) =>
        new(DateTime.SpecifyKind(timestamp, DateTimeKind.Utc), TimeSpan.Zero);

    private static DateTimeOffset? Utc(DateTime? timestamp) => timestamp is { } value ? Utc(value) : null;
}

/// <summary>
/// The <c>businesses.verification_status</c> values read here: a verified provider, and one whose verification was
/// withdrawn, which ends a draft creator's access for good (03 §3.2, ST-060 S-13).
/// </summary>
public static class VerificationStatuses
{
    public const string Verified = "VERIFIED";
    public const string Revoked = "REVOKED";
}

/// <summary>
/// The <c>businesses.operational_status</c> values (03 §3.2, D036): the two that close a business, ACTIVE, and
/// SUSPENDED, which only staff set (API-40.15).
/// </summary>
public static class OperationalStatuses
{
    public const string Active = "ACTIVE";
    public const string Suspended = "SUSPENDED";
    public const string TemporarilyClosed = "TEMPORARILY_CLOSED";
    public const string PermanentlyClosed = "PERMANENTLY_CLOSED";
}
