using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>A business's four statuses (03 §3.2), and whether it is archived.</summary>
public sealed record BusinessStatusesDto(string Verification, string Publication, string Operational,
    string Management, bool IsArchived);

/// <summary>One business a search found (ST-081 design §3).</summary>
public sealed record FoundBusinessDto(Guid Id, string Name, string? LocalityName, BusinessStatusesDto Statuses);

public sealed record FoundBusinessesDto(IReadOnlyList<FoundBusinessDto> Items);

/// <summary>Someone behind the business: masked, never the whole number (UX-AD-05).</summary>
public sealed record BusinessPersonDto(Guid UserId, string MaskedPhone, string AccountStatus, bool IsOwner,
    bool IsCreator);

/// <summary>
/// A branch, archived ones included (DEC-053). A service-area branch shows its locality, never its address (LOC-05).
/// </summary>
public sealed record StaffBranchDto(Guid Id, string Name, string Status, string LocationType, string? LocalityName,
    int Version, IReadOnlyList<string> OpenFlags, SuspensionDto? Suspension);

/// <summary>
/// Why staff suspended it and when: the next admin reads this before lifting it (OPS-01.3). Null when it isn't
/// suspended. Staff alone see it (D-12).
/// </summary>
public sealed record SuspensionDto(string? ReasonCode, string? Note, DateTimeOffset At);

public sealed record StatusMoveDto(string Dimension, string? From, string To, string ReasonCode, DateTimeOffset At);

/// <summary>
/// Business 360's R0 part (SCR-AD-13; ST-081 design §3). The history's codes are staff's alone (D-12);
/// <c>Version</c> is what a reinstate sends as If-Match.
/// </summary>
public sealed record StaffBusinessDto(Guid Id, string Name, PreviousNamesDto? PreviousNames,
    BusinessStatusesDto Statuses, SuspensionDto? Suspension, bool HasRenameWaiting,
    StaffWebsiteDto Website, int Version, IReadOnlyList<BusinessPersonDto> People,
    IReadOnlyList<StaffBranchDto> Branches, IReadOnlyList<StatusMoveDto> History);

/// <summary>What a search may ask for: a name, or an id.</summary>
public static class BusinessSearch
{
    public const int MinimumLength = 3;
    public const int MaximumLength = 100;

    /// <summary>
    /// A phone number is refused: this search is a GET, and a number in an address stays in logs and history (design
    /// §3). A number that is part of a name ("Studio 11") passes.
    /// </summary>
    public static Error? ProblemOf(string text)
    {
        if (text.Length is < MinimumLength or > MaximumLength)
            return ProviderErrors.FieldValidation("q", ProviderFieldCodes.Invalid,
                $"q must be {MinimumLength} to {MaximumLength} characters.");
        return ContactText.HasContactDetails(text)
            ? ProviderErrors.FieldValidation("q", ProviderErrors.ContactDetailsNotAllowed,
                "Search a business by its name or id. Look a phone number up under People.")
            : null;
    }

    /// <summary>The text for ILIKE, its wildcards taken literally.</summary>
    public static string Escaped(string text) =>
        text.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
}

/// <summary>What <see cref="BusinessLookup"/> asks other modules (CS-13).</summary>
public sealed record BusinessLookupDependencies(IStaffQueries Staff, IProviderRoles Roles,
    ISearchVocabularySource Vocabulary, IAuditReads Audits);

/// <summary>
/// ST-081 design §3: staff find a business by name or id and read its page. Whoever has a part in the business can't
/// read its page, which shows why staff acted.
/// </summary>
public sealed class BusinessLookup(IDbConnectionFactory database, BusinessParties parties,
    BusinessLookupDependencies dependencies)
{
    private const int MaximumFound = 20;
    private const int MaximumMoves = 50;

    private const string StatusColumns = """
        business.verification_status AS verification, business.publication_status AS publication,
               business.operational_status AS operational, business.management_status AS management,
               business.archived_at IS NOT NULL AS isArchived
        """;

    private const string FoundSql = $"""
        SELECT business.id, business.display_name AS name,
               (SELECT branch.locality_id FROM provider.branches branch
                WHERE branch.business_id = business.id AND branch.locality_id IS NOT NULL
                ORDER BY branch.archived_at NULLS FIRST, branch.created_at, branch.id LIMIT 1) AS localityId,
               {StatusColumns}
        FROM provider.businesses business
        """;

    // ix_business_name_trgm serves both conditions; the nearest names come first.
    private const string ByNameSql = $"""
        {FoundSql}
        WHERE business.display_name ILIKE @pattern OR business.display_name % @text
        ORDER BY similarity(business.display_name, @text) DESC, business.id
        LIMIT @limit
        """;

    private const string ByIdSql = $"{FoundSql} WHERE business.id = @id";

    public async Task<Result<FoundBusinessesDto>> SearchAsync(string? typed, CancellationToken ct)
    {
        var text = typed?.Trim() ?? "";
        var isId = Guid.TryParse(text, out var id);
        if (!isId && BusinessSearch.ProblemOf(text) is { } invalid) return Result<FoundBusinessesDto>.Fail(invalid);
        await using var connection = await database.OpenAsync(ct);
        var rows = await connection.QueryAsync<FoundRow>(new CommandDefinition(isId ? ByIdSql : ByNameSql,
            new { id, text, pattern = $"%{BusinessSearch.Escaped(text)}%", limit = MaximumFound },
            cancellationToken: ct));
        var names = await LocalityNamesAsync(ct);
        return Result<FoundBusinessesDto>.Ok(new FoundBusinessesDto(rows.Select(row =>
            new FoundBusinessDto(row.Id, row.Name, NameOf(names, row.LocalityId), row.Statuses())).ToList()));
    }

    public async Task<Result<StaffBusinessDto>> GetAsync(Guid caller, Guid businessId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var business = await connection.QuerySingleOrDefaultAsync<PageRow>(new CommandDefinition($"""
            SELECT business.id, business.display_name AS name, business.previous_display_name AS previousName,
                   business.previous_display_name_kn AS previousNameKn,
                   business.previous_name_replaced_at AS previousReplacedAt,
                   business.name_review_since IS NOT NULL AS hasRenameWaiting,
                   business.approved_website_url AS approvedWebsite, business.previous_website_url AS previousWebsite,
                   business.previous_website_ended_at AS previousWebsiteEndedAt,
                   ({BusinessWebsites.WaitsSql}) AS isWebsiteWaiting, business.created_by AS createdBy,
                   business.version, {StatusColumns}
            FROM provider.businesses business WHERE business.id = @businessId
            """, new { businessId }, cancellationToken: ct));
        if (business is null) return Result<StaffBusinessDto>.Fail(EnforcementErrors.BusinessNotFound);
        if (await parties.IsPartyAsync(connection, null, caller, businessId, ct))
            return Result<StaffBusinessDto>.Fail(EnforcementErrors.ConflictOfInterest);
        var suspensions = await SuspensionsAsync(connection, AuditActions.BusinessSuspended,
            business.Operational == OperationalStatuses.Suspended ? [business.Id] : [], ct);
        return Result<StaffBusinessDto>.Ok(new StaffBusinessDto(business.Id, business.Name, business.PreviousNames(),
            business.Statuses(), suspensions.GetValueOrDefault(business.Id), business.HasRenameWaiting,
            business.Website(), business.Version,
            await PeopleAsync(connection, business, ct), await BranchesAsync(connection, businessId, ct),
            await HistoryAsync(connection, businessId, ct)));
    }

    private async Task<IReadOnlyList<BusinessPersonDto>> PeopleAsync(NpgsqlConnection connection, PageRow business,
        CancellationToken ct)
    {
        var owners = await dependencies.Roles.OwnersOfAsync(connection, business.Id, ct);
        var ids = owners.Append(business.CreatedBy.GetValueOrDefault()).Distinct().ToList();
        return (await dependencies.Staff.SummariesAsync(connection, null, ids, ct))
            .Select(person => new BusinessPersonDto(person.Id, person.MaskedPhone, person.Status,
                owners.Contains(person.Id), person.Id == business.CreatedBy))
            .OrderByDescending(person => person.IsOwner).ThenBy(person => person.UserId).ToList();
    }

    private async Task<IReadOnlyList<StaffBranchDto>> BranchesAsync(NpgsqlConnection connection, Guid businessId,
        CancellationToken ct)
    {
        var rows = (await connection.QueryAsync<BranchLine>(new CommandDefinition("""
            SELECT id, name, status, location_type AS locationType, locality_id AS localityId, version,
                   location_review_reason AS locationFlag, contact_review_reason AS contactFlag
            FROM provider.branches WHERE business_id = @businessId
            ORDER BY archived_at NULLS FIRST, created_at, id
            """, new { businessId }, cancellationToken: ct))).ToList();
        var names = await LocalityNamesAsync(ct);
        var suspensions = await SuspensionsAsync(connection, AuditActions.BranchSuspended,
            rows.Where(row => row.Status == BranchStatuses.Suspended).Select(row => row.Id).ToList(), ct);
        return rows.Select(row => new StaffBranchDto(row.Id, row.Name, row.Status, row.LocationType,
            NameOf(names, row.LocalityId), row.Version,
            new[] { row.LocationFlag, row.ContactFlag }.OfType<string>().ToList(),
            suspensions.GetValueOrDefault(row.Id))).ToList();
    }

    private async Task<Dictionary<Guid, SuspensionDto>> SuspensionsAsync(NpgsqlConnection connection, string action,
        IReadOnlyCollection<Guid> suspendedIds, CancellationToken ct) =>
        (await dependencies.Audits.LatestAsync(connection, null, action, suspendedIds, ct))
        .ToDictionary(reason => reason.TargetId,
            reason => new SuspensionDto(reason.ReasonCode, reason.Note, reason.At));

    private static async Task<IReadOnlyList<StatusMoveDto>> HistoryAsync(NpgsqlConnection connection, Guid businessId,
        CancellationToken ct) =>
        (await connection.QueryAsync<(string Dimension, string? From, string To, string Reason, DateTime At)>(
            new CommandDefinition("""
                SELECT dimension, from_status, to_status, reason_code, occurred_at
                FROM provider.business_status_history WHERE business_id = @businessId
                ORDER BY occurred_at DESC, id DESC LIMIT @limit
                """, new { businessId, limit = MaximumMoves }, cancellationToken: ct)))
        .Select(row => new StatusMoveDto(row.Dimension, row.From, row.To, row.Reason, CaseCore.Utc(row.At))).ToList();

    private async Task<Dictionary<Guid, string>> LocalityNamesAsync(CancellationToken ct) =>
        (await dependencies.Vocabulary.GetAsync(ct)).Localities
        .ToDictionary(locality => locality.Id, locality => locality.NameEn);

    private static string? NameOf(Dictionary<Guid, string> names, Guid? localityId) =>
        names.GetValueOrDefault(localityId.GetValueOrDefault());

    private abstract record StatusRow
    {
        public required string Verification { get; init; }
        public required string Publication { get; init; }
        public required string Operational { get; init; }
        public required string Management { get; init; }
        public bool IsArchived { get; init; }

        public BusinessStatusesDto Statuses() => new(Verification, Publication, Operational, Management, IsArchived);
    }

    private sealed record FoundRow : StatusRow
    {
        public Guid Id { get; init; }
        public required string Name { get; init; }
        public Guid? LocalityId { get; init; }
    }

    private sealed record PageRow : StatusRow
    {
        public Guid Id { get; init; }
        public required string Name { get; init; }
        public string? PreviousName { get; init; }
        public string? PreviousNameKn { get; init; }
        public DateTime? PreviousReplacedAt { get; init; }
        public bool HasRenameWaiting { get; init; }
        public string? ApprovedWebsite { get; init; }
        public string? PreviousWebsite { get; init; }
        public DateTime? PreviousWebsiteEndedAt { get; init; }
        public bool IsWebsiteWaiting { get; init; }
        public Guid? CreatedBy { get; init; }
        public int Version { get; init; }

        /// <summary>DEC-056: the names before the last approved rename, set together with their time.</summary>
        public PreviousNamesDto? PreviousNames() => PreviousReplacedAt is { } replacedAt
            ? new PreviousNamesDto(PreviousName!, PreviousNameKn, CaseCore.Utc(replacedAt))
            : null;

        /// <summary>ST-121: ck_business_previous_website_together sets the last link with its time.</summary>
        public StaffWebsiteDto Website() => new(
            ApprovedWebsite is null ? null : WebsiteLinkDto.Of(ApprovedWebsite),
            PreviousWebsiteEndedAt is { } endedAt
                ? new PreviousWebsiteDto(PreviousWebsite!, CaseCore.Utc(endedAt))
                : null, IsWebsiteWaiting);
    }

    private sealed record BranchLine(Guid Id, string Name, string Status, string LocationType, Guid? LocalityId,
        int Version, string? LocationFlag, string? ContactFlag);
}
