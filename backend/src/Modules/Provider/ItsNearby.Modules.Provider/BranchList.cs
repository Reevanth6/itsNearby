using System.Data;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>API-40.6b: a branch's location waits for staff, and why (the reason code only; architect F11).</summary>
public sealed record BranchListLocationReviewDto(string Reason);

/// <summary>API-40.6b: the branch's last live status, current until it expires (01 §4.7, INV-06).</summary>
public sealed record BranchListLiveStatusDto(string Status, DateTimeOffset ExpiresAt, bool IsCurrent);

/// <summary>
/// API-40.6b: a branch in its business's list (ST-053 design §14, architect F11, security review ST-053 S-1).
/// <see cref="PublishBlockers"/> are API-40.13's checklist codes for the branch as it is now. No address and no point,
/// public or private (LOC-05). <see cref="LiveStatusTag"/> is the tag of the raw live-status row, so a change queued
/// from the phone's Today screen has its precondition (ST-054 design §9.2 item 2).
/// <see cref="IsLocationApproximate"/>: its public place came from the typed address, until its owner confirms it at
/// the shop (ADR-13 safeguard 3; ST-119 slice 5). It says nothing of where that is.
/// </summary>
public sealed record ProviderBranchSummaryDto(
    Guid Id,
    string Name,
    string? NameKn,
    string Status,
    string LocationType,
    string? LocalityName,
    int Version,
    IReadOnlyList<string> PublishBlockers,
    bool HasHours,
    BranchListLocationReviewDto? LocationReview,
    BranchListLiveStatusDto? LiveStatus,
    string LiveStatusTag,
    bool IsLocationApproximate);

/// <summary>API-40.6b's answer: the caller's visible branches by name; not paged, PROV-04.2 bounds them.</summary>
public sealed record ProviderBranchListDto(IReadOnlyList<ProviderBranchSummaryDto> Items);

/// <summary>What <see cref="BranchListService"/> reads with besides the database (CS-13).</summary>
public sealed record BranchListSources(ProviderScope Scope, ISearchVocabularySource Vocabulary, IClock Clock);

/// <summary>
/// API-40.6b <c>GET /v1/provider/businesses/{id}/branches</c> (ST-053 design §14, DEC-054 item 9): one set-based read
/// of the caller's visible branches (<see cref="ProviderScope.VisibleBranchesAsync"/>), each with the publish
/// checklist's facts in the same statement (<see cref="PublishFactsSql"/>), so the list costs the same few queries
/// for one branch or fifty. Archived branches are left out. A business the caller may not see, an archived one and
/// an unknown id are the same 404 (API-04.2, S-1).
/// </summary>
public sealed class BranchListService(IDbConnectionFactory database, BranchListSources sources)
{
    private const string ListSql = $"""
        SELECT branch.id, branch.name, branch.name_kn AS nameKn, branch.version, branch.locality_id AS localityId,
               branch.location_review_reason AS locationReviewReason,
               coalesce(branch.location_type <> 'SERVICE_AREA_ONLY' AND branch.location_source = 'GEOCODED_ADDRESS',
                        false) AS isLocationApproximate,
               business.management_status AS managementStatus,
               live.status, live.set_at AS setAt, live.expires_at AS expiresAt,
               {PublishFactsSql.Columns}
        {PublishFactsSql.BranchAndBusiness}
        LEFT JOIN provider.branch_live_status live ON live.branch_id = branch.id
        WHERE business.id = @businessId AND branch.archived_at IS NULL
          AND (@isAll OR branch.id = ANY(@branchIds))
        ORDER BY branch.name, branch.id
        """;

    // Where Dapper starts the live status (null without a row: its first column is null) and the publish facts.
    private const string SplitColumns = "status,verificationStatus";

    public async Task<Result<ProviderBranchListDto>> ListAsync(Guid caller, Guid businessId, string locale,
        CancellationToken ct)
    {
        List<ListedBranch> rows;
        await using (var connection = await database.OpenAsync(ct))
        {
            // One snapshot, as the preview's: the visibility and the list read the same moment (API-04.2).
            await using var snapshot = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            var business = await ProviderScope.BusinessAsync(connection, null, businessId, BusinessLock.None, ct);
            var visibility = business is null
                ? BranchVisibility.None
                : await sources.Scope.VisibleBranchesAsync(connection, caller, business, ct);
            if (visibility.IsNone) return Result<ProviderBranchListDto>.Fail(ProviderErrors.NotFound);
            rows = await ReadAsync(connection, businessId, visibility, ct);
            await snapshot.CommitAsync(ct);
        }
        var listed = new ListContext(await sources.Vocabulary.GetAsync(ct), locale, sources.Clock.UtcNow);
        return Result<ProviderBranchListDto>.Ok(new ProviderBranchListDto(
            rows.Select(row => SummaryOf(row, listed)).ToList()));
    }

    private static async Task<List<ListedBranch>> ReadAsync(NpgsqlConnection connection, Guid businessId,
        BranchVisibility visibility, CancellationToken ct) =>
        (await connection.QueryAsync<BranchListRow, LiveStatusRow?, PublishFacts, ListedBranch>(
            new CommandDefinition(ListSql,
                new { businessId, isAll = visibility.IsAll, branchIds = visibility.BranchIds.ToArray() },
                cancellationToken: ct),
            (row, liveStatus, facts) => new ListedBranch(row, liveStatus, facts), splitOn: SplitColumns)).ToList();

    private static ProviderBranchSummaryDto SummaryOf(ListedBranch listedBranch, ListContext listed)
    {
        var (row, liveStatusRow, facts) = listedBranch;
        // F11: the profile's rule, so a listing nobody manages shows none (D037).
        var liveStatus = ProfileBuilder.LiveStatus(liveStatusRow, row.ManagementStatus, listed.Now);
        return new ProviderBranchSummaryDto(row.Id, row.Name, row.NameKn, facts.BranchStatus, facts.LocationType,
            ProfileBuilder.LocalityName(row.LocalityId, listed.Vocabulary, listed.Locale), row.Version,
            PublishCheck.ErrorsOf(facts).Select(error => error.Code).ToList(), HasHours: facts.HoursRows > 0,
            row.LocationReviewReason is { } reason ? new BranchListLocationReviewDto(reason) : null,
            liveStatus is null
                ? null
                : new BranchListLiveStatusDto(liveStatus.Status, liveStatus.ExpiresAt, liveStatus.IsCurrent),
            LiveStatusTags.Of(row.Id, liveStatusRow?.SetAt), row.IsLocationApproximate);
    }

    private sealed record ListContext(SearchVocabulary Vocabulary, string Locale, DateTimeOffset Now);

    private sealed record ListedBranch(BranchListRow Row, LiveStatusRow? LiveStatus, PublishFacts Facts);

    private sealed record BranchListRow
    {
        public Guid Id { get; init; }
        public required string Name { get; init; }
        public string? NameKn { get; init; }
        public int Version { get; init; }
        public Guid? LocalityId { get; init; }
        public string? LocationReviewReason { get; init; }
        public bool IsLocationApproximate { get; init; }
        public required string ManagementStatus { get; init; }
    }
}
