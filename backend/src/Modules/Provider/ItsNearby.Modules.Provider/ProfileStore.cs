using Dapper;
using ItsNearby.Infrastructure;
using Npgsql;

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
               data_stale_since AS dataStaleSince, greatest(branch_updated_at, business_updated_at) AS updatedAt,
               website
        FROM provider.v_public_branches WHERE branch_id = @branchId;

        SELECT category_id AS categoryId, is_primary AS isPrimary FROM provider.business_categories
        WHERE business_id = (SELECT business_id FROM provider.v_public_branches WHERE branch_id = @branchId);
        """;

    /// <summary>
    /// The preview's branch (ST-053 design §14, architect F9, security review ST-053 S-4): the view's columns and its
    /// LOC-05 rules (no point or address for a <c>SERVICE_AREA_ONLY</c> branch), over a branch of any status. Whether
    /// it or its business is archived is the caller's permission check (<see cref="BranchAccess"/>), made in the
    /// same snapshot. Keep it in step with <c>v_public_branches</c> (0086): <c>BranchPreviewApiTests</c> compare a
    /// published branch's preview with its API-21.1 answer.
    /// </summary>
    private const string PreviewBranchSql = """
        SELECT branch.id AS branchId, branch.business_id AS businessId, branch.name, branch.name_kn AS nameKn,
               business.display_name AS businessName, business.display_name_kn AS businessNameKn,
               business.description, business.slug::text AS slug, branch.location_type AS locationType,
               CASE WHEN branch.location_type <> 'SERVICE_AREA_ONLY' THEN ST_Y(branch.public_point::geometry) END
                 AS lat,
               CASE WHEN branch.location_type <> 'SERVICE_AREA_ONLY' THEN ST_X(branch.public_point::geometry) END
                 AS lon,
               CASE WHEN branch.location_type <> 'SERVICE_AREA_ONLY' THEN branch.public_address_text END
                 AS publicAddressText,
               coalesce(branch.location_type <> 'SERVICE_AREA_ONLY' AND branch.location_source = 'GEOCODED_ADDRESS',
                        false) AS isLocationApproximate,
               branch.locality_id AS localityId, business.verification_status AS verificationStatus,
               business.verified_at AS verifiedAt, business.operational_status AS operationalStatus,
               business.management_status AS managementStatus, branch.data_stale_since AS dataStaleSince,
               greatest(branch.updated_at, business.updated_at) AS updatedAt,
               business.approved_website_url AS website
        FROM provider.branches branch
        JOIN provider.businesses business ON business.id = branch.business_id
        WHERE branch.id = @branchId;

        SELECT category_id AS categoryId, is_primary AS isPrimary FROM provider.business_categories
        WHERE business_id = (SELECT business_id FROM provider.branches WHERE id = @branchId);
        """;

    // A branch's own rows, read by id alone, after its first statement (the public one or the preview's).
    private const string BranchRowsSql = """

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

        SELECT EXISTS (SELECT 1 FROM provider.branch_contacts
                       WHERE branch_id = @branchId AND kind = 'PHONE' AND is_public);
        """;

    // API-21.0: only for a caller who passed the default policy (the preview's caller always has). Read only when the
    // first statement found the branch, as every statement here is; ordered as the view's public_contacts.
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
        FROM provider.businesses business
        WHERE id = @businessId AND publication_status = 'PUBLISHED' AND archived_at IS NULL
          AND operational_status <> 'SUSPENDED' AND {StarterListings.VisibleSql};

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
            BranchSql + BranchRowsSql + (includeContacts ? ContactsSql : ""), BranchParameters(branchId, today),
            cancellationToken: ct));

        var branch = await results.ReadSingleOrDefaultAsync<PublicBranchRow>();
        return branch is null ? null : await RowsOfAsync(results, branch, includeContacts);
    }

    /// <summary>
    /// The preview's rows (ST-053 design §14) for a branch of any status, on the caller's connection. The caller has
    /// found the branch allowed in the same snapshot (a repeatable-read transaction), so it is there; its public
    /// contacts are read, as for a signed-in reader (security review ST-053 S-4).
    /// </summary>
    public static async Task<BranchProfileRows> ReadPreviewAsync(NpgsqlConnection connection, Guid branchId,
        DateOnly today, CancellationToken ct)
    {
        await using var results = await connection.QueryMultipleAsync(new CommandDefinition(
            PreviewBranchSql + BranchRowsSql + ContactsSql, BranchParameters(branchId, today), cancellationToken: ct));
        return await RowsOfAsync(results, await results.ReadSingleAsync<PublicBranchRow>(), includeContacts: true);
    }

    private static object BranchParameters(Guid branchId, DateOnly today) =>
        new { branchId, firstDate = DayStart(today.AddDays(-1)), lastDate = DayStart(LastDate(today)) };

    private static async Task<BranchProfileRows> RowsOfAsync(SqlMapper.GridReader results, PublicBranchRow branch,
        bool includeContacts) =>
        new(branch,
            (await results.ReadAsync<BusinessCategoryRow>()).ToList(),
            (await results.ReadAsync<WeeklyHoursRow>()).ToList(),
            (await results.ReadAsync<SpecialHoursRow>()).ToList(),
            await results.ReadSingleOrDefaultAsync<LiveStatusRow>(),
            (await results.ReadAsync<ServiceAreaRow>()).ToList(),
            await results.ReadSingleAsync<bool>(),
            includeContacts ? (await results.ReadAsync<ContactRow>()).ToList() : null);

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
