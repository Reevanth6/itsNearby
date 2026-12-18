using Dapper;
using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// Reads public profiles (API-21.1, API-21.4) in one round trip each. A branch is read through
/// <c>provider.v_public_branches</c>, which holds public branches only and never a service-area branch's point or
/// address (03 §3.15, LOC-05). The hours read reach from yesterday, whose overnight hours may still be open, to
/// <see cref="OpeningHours.LookAheadDays"/> ahead, for the next change. Times are read as <c>interval</c>: Npgsql
/// reads <c>time</c> as <see cref="TimeOnly"/>, which can't hold 24:00 (the end of a day open all day).
/// </summary>
public sealed class ProfileStore(IDbConnectionFactory database)
{
    /// <summary>PROV-04.2: a business lists at most 50 branches.</summary>
    public const int BranchListLimit = 50;

    private const string BranchSql = """
        SELECT branch_id AS branchId, business_id AS businessId, name, name_kn AS nameKn,
               business_name AS businessName, business_name_kn AS businessNameKn, description, slug::text AS slug,
               location_type AS locationType,
               ST_Y(public_point::geometry) AS lat, ST_X(public_point::geometry) AS lon,
               public_address_text AS publicAddressText, is_location_approximate AS isLocationApproximate,
               locality_id AS localityId, verification_status AS verificationStatus, verified_at AS verifiedAt,
               operational_status AS operationalStatus, management_status AS managementStatus,
               data_stale_since AS dataStaleSince, greatest(branch_updated_at, business_updated_at) AS updatedAt
        FROM provider.v_public_branches WHERE branch_id = @branchId;

        SELECT category_id AS categoryId, is_primary AS isPrimary FROM provider.business_categories
        WHERE business_id = (SELECT business_id FROM provider.v_public_branches WHERE branch_id = @branchId);

        SELECT branch_id AS branchId, schedule_kind AS scheduleKind, day_of_week::int AS dayOfWeek,
               opens_at::interval AS opensAt, closes_at::interval AS closesAt, updated_at AS updatedAt
        FROM provider.branch_hours WHERE branch_id = @branchId
        ORDER BY array_position(ARRAY['OPENING', 'SERVICE', 'EMERGENCY'], schedule_kind), day_of_week, opens_at;

        SELECT branch_id AS branchId, date_from AS dateFrom, date_to AS dateTo, kind, opens_at::interval AS opensAt,
               closes_at::interval AS closesAt, note, updated_at AS updatedAt
        FROM provider.branch_special_hours
        WHERE branch_id = @branchId AND date_to >= @firstDate::date AND date_from <= @lastDate::date
        ORDER BY date_from, date_to, opens_at;

        SELECT status, set_at AS setAt, expires_at AS expiresAt
        FROM provider.branch_live_status WHERE branch_id = @branchId;

        SELECT kind, radius_m AS radiusM, locality_ids AS localityIds
        FROM provider.service_areas WHERE branch_id = @branchId ORDER BY created_at, id;
        """;

    // API-21.0: only for a caller who passed the default policy. Read only when the first statement found the branch
    // public, as every statement here is; ordered as the view's public_contacts.
    private const string ContactsSql = """

        SELECT kind, value, is_primary AS isPrimary FROM provider.branch_contacts
        WHERE branch_id = @branchId AND is_public ORDER BY kind, is_primary DESC, id;
        """;

    // The branches a business lists (PROV-04.2): read once for the list, and for their hours and special hours.
    private const string ListedBranchIds = """
        SELECT branch_id FROM provider.v_public_branches WHERE business_id = @businessId
        ORDER BY name, branch_id LIMIT @branchListLimit
        """;

    // The business's own visibility rule, beside the view's for branches (03 §3.15 has no business view).
    private const string BusinessSql = $"""
        SELECT id, display_name AS name, display_name_kn AS nameKn, verification_status AS verificationStatus,
               operational_status AS operationalStatus
        FROM provider.businesses
        WHERE id = @businessId AND publication_status = 'PUBLISHED' AND archived_at IS NULL
          AND operational_status <> 'SUSPENDED';

        SELECT category_id AS categoryId, is_primary AS isPrimary FROM provider.business_categories
        WHERE business_id = @businessId;

        SELECT branch_id AS id, name, location_type AS locationType, locality_id AS localityId
        FROM provider.v_public_branches WHERE branch_id IN ({ListedBranchIds})
        ORDER BY name, branch_id;

        SELECT branch_id AS branchId, schedule_kind AS scheduleKind, day_of_week::int AS dayOfWeek,
               opens_at::interval AS opensAt, closes_at::interval AS closesAt, updated_at AS updatedAt
        FROM provider.branch_hours WHERE branch_id IN ({ListedBranchIds});

        SELECT branch_id AS branchId, date_from AS dateFrom, date_to AS dateTo, kind, opens_at::interval AS opensAt,
               closes_at::interval AS closesAt, note, updated_at AS updatedAt
        FROM provider.branch_special_hours
        WHERE branch_id IN ({ListedBranchIds}) AND date_to >= @firstDate::date AND date_from <= @lastDate::date;
        """;

    /// <summary>
    /// The branch's rows, or null when it isn't public. Its public contacts are read only when
    /// <paramref name="includeContacts"/> (a caller who passed the default policy, API-21.0); else they are null.
    /// </summary>
    public async Task<BranchProfileRows?> ReadBranchAsync(Guid branchId, DateOnly today, bool includeContacts,
        CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var results = await connection.QueryMultipleAsync(new CommandDefinition(
            includeContacts ? BranchSql + ContactsSql : BranchSql,
            new { branchId, firstDate = DayStart(today.AddDays(-1)), lastDate = DayStart(LastDate(today)) },
            cancellationToken: ct));

        var branch = await results.ReadSingleOrDefaultAsync<PublicBranchRow>();
        if (branch is null) return null;

        return new BranchProfileRows(branch,
            (await results.ReadAsync<BusinessCategoryRow>()).ToList(),
            (await results.ReadAsync<WeeklyHoursRow>()).ToList(),
            (await results.ReadAsync<SpecialHoursRow>()).ToList(),
            await results.ReadSingleOrDefaultAsync<LiveStatusRow>(),
            (await results.ReadAsync<ServiceAreaRow>()).ToList(),
            includeContacts ? (await results.ReadAsync<ContactRow>()).ToList() : null);
    }

    public async Task<BusinessProfileRows?> ReadBusinessAsync(Guid businessId, DateOnly today, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var results = await connection.QueryMultipleAsync(new CommandDefinition(BusinessSql,
            new
            {
                businessId,
                branchListLimit = BranchListLimit,
                firstDate = DayStart(today.AddDays(-1)),
                lastDate = DayStart(LastDate(today)),
            },
            cancellationToken: ct));

        var business = await results.ReadSingleOrDefaultAsync<PublicBusinessRow>();
        if (business is null) return null;

        return new BusinessProfileRows(business,
            (await results.ReadAsync<BusinessCategoryRow>()).ToList(),
            (await results.ReadAsync<BranchSummaryRow>()).ToList(),
            (await results.ReadAsync<WeeklyHoursRow>()).ToList(),
            (await results.ReadAsync<SpecialHoursRow>()).ToList());
    }

    private static DateOnly LastDate(DateOnly today) => today.AddDays(OpeningHours.LookAheadDays);

    /// <summary>Dapper can't send a <see cref="DateOnly"/>; the SQL casts this back to a date.</summary>
    private static DateTime DayStart(DateOnly date) => date.ToDateTime(TimeOnly.MinValue);
}
