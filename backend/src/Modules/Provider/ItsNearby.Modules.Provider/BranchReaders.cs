using System.Data.Common;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The open periods and live status search's filters store (ST-040 slice 2, 01 §3.5). Used by the worker, which has
/// no vocabulary: this reader needs none.
/// </summary>
public sealed class BranchAvailabilityReader : IBranchAvailabilitySource
{
    private const string ListSql = """
        SELECT branch_id FROM provider.v_public_branches WHERE branch_id > @afterId ORDER BY branch_id LIMIT @limit
        """;

    public async Task<IReadOnlyList<BranchAvailability>> ReadAsync(IReadOnlyCollection<Guid> branchIds,
        DateTimeOffset from, DateTimeOffset until, DbTransaction transaction, CancellationToken ct)
    {
        var batch = await BranchBatch.ReadAsync(ConnectionOf(transaction), transaction, new BranchBatchQuery(branchIds,
            OpeningHours.LocalDate(from).AddDays(-1), OpeningHours.LocalDate(until)), ct);
        return batch.Branches.Select(branch => AvailabilityOf(branch, batch, from, until)).ToList();
    }

    public async Task<IReadOnlyList<Guid>> ListPublicBranchIdsAsync(Guid afterId, int limit,
        DbTransaction transaction, CancellationToken ct) =>
        (await ConnectionOf(transaction).QueryAsync<Guid>(new CommandDefinition(ListSql, new { afterId, limit },
            transaction, cancellationToken: ct))).ToList();

    private static BranchAvailability AvailabilityOf(BranchStatusRow branch, BranchBatch batch,
        DateTimeOffset from, DateTimeOffset until)
    {
        var isClosed = ProfileBuilder.IsClosed(branch.OperationalStatus);
        var hours = batch.HoursOf(branch.BranchId);
        var periods = hours.PeriodsBetween(from, until, isClosed)
            .Select(period => new TimeRange(period.Start, period.End)).ToList();
        var weeklyOpenMinutes = hours.WeeklyOpenMinutes(isClosed)
            ?.Select(range => new WeekMinutes(range.Start, range.End)).ToList();
        var specialDates = hours.SpecialDates().Select(span => new DateSpan(span.From, span.To)).ToList();
        var liveStatus = isClosed
            ? null
            : ProfileBuilder.LiveStatus(batch.LiveStatusOf(branch.BranchId), branch.ManagementStatus, from);
        DateTimeOffset? liveAvailableUntil =
            liveStatus is { Status: LiveStatuses.Available, IsCurrent: true } ? liveStatus.ExpiresAt : null;
        return new BranchAvailability(branch.BranchId, periods, weeklyOpenMinutes, specialDates, liveAvailableUntil);
    }

    private static DbConnection ConnectionOf(DbTransaction transaction) =>
        transaction.Connection ?? throw new InvalidOperationException("The transaction has already ended.");
}

/// <summary>The branch details of a page of search cards (07 SR-2 step 4, 03 §4.7), in one round trip.</summary>
public sealed class BranchCardReader(IDbConnectionFactory database, ISearchVocabularySource vocabularySource)
    : IBranchCardSource
{
    public async Task<IReadOnlyDictionary<Guid, BranchCard>> ReadAsync(BranchCardRequest request,
        CancellationToken ct)
    {
        if (request.BranchIds.Count == 0) return new Dictionary<Guid, BranchCard>();

        var today = OpeningHours.LocalDate(request.Now);
        BranchBatch batch;
        await using (var connection = await database.OpenAsync(ct))
            batch = await BranchBatch.ReadAsync(connection, null, new BranchBatchQuery(request.BranchIds,
                today.AddDays(-1), today, request.IncludePrimaryPhones), ct);
        var vocabulary = await vocabularySource.GetAsync(ct);
        return batch.Branches.ToDictionary(branch => branch.BranchId,
            branch => CardOf(branch, batch, vocabulary, request.Locale, request.Now));
    }

    /// <summary>
    /// A card's details: today only (open now and today's intervals), not the profile's year-long walk for the next
    /// change. A closed business shows no live status (01 §4.6), nor does an unmanaged one (V2-LIF-03.1).
    /// </summary>
    private static BranchCard CardOf(BranchStatusRow branch, BranchBatch batch, SearchVocabulary vocabulary,
        string locale, DateTimeOffset now)
    {
        var isClosed = ProfileBuilder.IsClosed(branch.OperationalStatus);
        var hours = batch.HoursOf(branch.BranchId);
        var todayHours = hours.IntervalsOn(OpeningHours.LocalDate(now), isClosed)
            .Select(interval => new CardHours(ProfileBuilder.HoursText(interval.OpensAt),
                ProfileBuilder.HoursText(interval.ClosesAt)))
            .ToList();
        var liveStatus = isClosed
            ? null
            : ProfileBuilder.LiveStatus(batch.LiveStatusOf(branch.BranchId), branch.ManagementStatus, now);
        return new BranchCard(branch.BranchId, CardNameOf(branch, locale),
            ProfileBuilder.LocalityName(branch.LocalityId, vocabulary, locale),
            hours.IsOpenAt(now, isClosed), todayHours,
            liveStatus is null
                ? null
                : new CardLiveStatus(liveStatus.Status, liveStatus.SetAt, liveStatus.ExpiresAt, liveStatus.IsCurrent),
            branch.ManagementStatus, branch.OperationalStatus, branch.LocationType, branch.Slug,
            batch.PrimaryPhones.GetValueOrDefault(branch.BranchId), branch.IsLocationApproximate,
            HasPhone: batch.PrimaryPhones.ContainsKey(branch.BranchId));
    }

    /// <summary>
    /// ST-051 UX §19, design §21: the business named with the branch. In Kannada each part takes its Kannada name
    /// where it has one (D013). Which parts to show is judged in one script: Kannada when both parts have Kannada
    /// names, English otherwise, so a branch with no Kannada name isn't shown after its business's Kannada name.
    /// </summary>
    internal static string CardNameOf(BranchStatusRow branch, string locale)
    {
        if (locale != "kn") return BranchNames.Combine(branch.BusinessName, branch.Name, BranchNames.CardJoiner);
        var parts = branch.BusinessNameKn is { } businessNameKn && branch.NameKn is { } branchNameKn
            ? BranchNames.PartsToShow(businessNameKn, branchNameKn)
            : BranchNames.PartsToShow(branch.BusinessName, branch.Name);
        return BranchNames.Show(parts, branch.BusinessNameKn ?? branch.BusinessName, branch.NameKn ?? branch.Name,
            BranchNames.CardJoiner);
    }
}

/// <summary>
/// What a <see cref="BranchBatch"/> reads: special hours from <see cref="FirstDate"/> to <see cref="LastDate"/>, and
/// the numbers of the public primary phones only when <see cref="IncludePrimaryPhones"/> (ST-041, API-21.0).
/// </summary>
internal sealed record BranchBatchQuery(
    IReadOnlyCollection<Guid> BranchIds, DateOnly FirstDate, DateOnly LastDate, bool IncludePrimaryPhones = false);

/// <summary>
/// Many public branches at once: one batch, one round trip. The first statement reads the branches through
/// <c>provider.v_public_branches</c>; the others read their tables by id alone, and only the rows of branches the
/// first one returned are kept, so a branch that isn't public is simply absent and both readers see the same
/// branches. The other statements don't read the view, so it is planned once a page, not four times (ST-040 slice 2,
/// developer notes).
/// </summary>
internal sealed record BranchBatch(
    IReadOnlyList<BranchStatusRow> Branches, ILookup<Guid, WeeklyHoursRow> WeeklyHours,
    ILookup<Guid, SpecialHoursRow> SpecialHours, IReadOnlyDictionary<Guid, LiveStatusRow> LiveStatuses,
    IReadOnlyDictionary<Guid, string?> PrimaryPhones)
{
    private const string BranchesSql = """
        SELECT branch_id AS branchId, name, name_kn AS nameKn, business_name AS businessName,
               business_name_kn AS businessNameKn, locality_id AS localityId,
               operational_status AS operationalStatus, management_status AS managementStatus,
               location_type AS locationType, slug::text AS slug, is_location_approximate AS isLocationApproximate
        FROM provider.v_public_branches WHERE branch_id = ANY(@branchIds);

        SELECT branch_id AS branchId, schedule_kind AS scheduleKind, day_of_week::int AS dayOfWeek,
               opens_at::interval AS opensAt, closes_at::interval AS closesAt, updated_at AS updatedAt
        FROM provider.branch_hours WHERE branch_id = ANY(@branchIds);

        SELECT branch_id AS branchId, date_from AS dateFrom, date_to AS dateTo, kind, opens_at::interval AS opensAt,
               closes_at::interval AS closesAt, updated_at AS updatedAt
        FROM provider.branch_special_hours
        WHERE branch_id = ANY(@branchIds) AND date_to >= @firstDate::date AND date_from <= @lastDate::date;

        SELECT branch_id AS branchId, status, set_at AS setAt, expires_at AS expiresAt
        FROM provider.branch_live_status WHERE branch_id = ANY(@branchIds);

        -- ux_branch_primary_contact serves it: at most one primary phone a branch. A guest's read learns which branches
        -- have one (BUG-035); the number itself never leaves the database for them (API-21.0).
        SELECT branch_id AS branchId, CASE WHEN @includePrimaryPhones THEN value END AS value
        FROM provider.branch_contacts
        WHERE branch_id = ANY(@branchIds) AND kind = 'PHONE' AND is_primary AND is_public;
        """;

    /// <summary>The query's branches that are public, with their rows.</summary>
    public static async Task<BranchBatch> ReadAsync(DbConnection connection, DbTransaction? transaction,
        BranchBatchQuery query, CancellationToken ct)
    {
        await using var results = await connection.QueryMultipleAsync(new CommandDefinition(BranchesSql,
            new
            {
                includePrimaryPhones = query.IncludePrimaryPhones,
                branchIds = query.BranchIds.ToArray(),
                firstDate = DayStart(query.FirstDate),
                lastDate = DayStart(query.LastDate)
            },
            transaction, cancellationToken: ct));
        var branches = (await results.ReadAsync<BranchStatusRow>()).ToList();
        var publicIds = branches.Select(branch => branch.BranchId).ToHashSet();
        return new BranchBatch(branches,
            (await results.ReadAsync<WeeklyHoursRow>()).Where(row => publicIds.Contains(row.BranchId))
                .ToLookup(row => row.BranchId),
            (await results.ReadAsync<SpecialHoursRow>()).Where(row => publicIds.Contains(row.BranchId))
                .ToLookup(row => row.BranchId),
            (await results.ReadAsync<LiveStatusRow>()).Where(row => publicIds.Contains(row.BranchId))
                .ToDictionary(row => row.BranchId),
            (await results.ReadAsync<PrimaryPhoneRow>()).Where(row => publicIds.Contains(row.BranchId))
                .ToDictionary(row => row.BranchId, row => row.Value));
    }

    public OpeningHours HoursOf(Guid branchId) => new(
        WeeklyHours[branchId].Select(row => row.ToInterval()).ToList(),
        SpecialHours[branchId].Select(row => row.ToSpecialDay()).ToList());

    public LiveStatusRow? LiveStatusOf(Guid branchId) => LiveStatuses.GetValueOrDefault(branchId);

    /// <summary>Dapper can't send a <see cref="DateOnly"/>; the SQL casts this back to a date.</summary>
    private static DateTime DayStart(DateOnly date) => date.ToDateTime(TimeOnly.MinValue);
}

/// <summary>
/// A public branch's and its business's names, its locality, whether its point is approximate (ST-051 UX §12), and
/// the statuses its hours and live status depend on.
/// </summary>
public sealed record BranchStatusRow
{
    public Guid BranchId { get; init; }
    public required string Name { get; init; }
    public string? NameKn { get; init; }
    public required string BusinessName { get; init; }
    public string? BusinessNameKn { get; init; }
    public bool IsLocationApproximate { get; init; }
    public Guid? LocalityId { get; init; }
    public required string OperationalStatus { get; init; }
    public required string ManagementStatus { get; init; }
    public required string LocationType { get; init; }

    /// <summary>The business's slug, the first part of the profile path (ST-042, DEC-041).</summary>
    public required string Slug { get; init; }
}

/// <summary>That a branch has a public primary phone, and its number for a caller who may see it (ST-041).</summary>
internal sealed record PrimaryPhoneRow(Guid BranchId, string? Value);
