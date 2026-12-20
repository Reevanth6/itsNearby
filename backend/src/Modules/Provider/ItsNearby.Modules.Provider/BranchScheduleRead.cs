using System.Data;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// <c>GET /v1/provider/branches/{id}/schedule</c> (ST-054 design §9.2 item 4): what the phone's live-status and hours
/// screens read. API-40.7's schedule, version and live-status tag, with the branch's names, whether it is open now and
/// when "Until closing" would end (null when it can't be chosen: the branch isn't open now). No address, private or
/// public, and no point (security review ST-054 S-4, LOC-05): the phone sets no location in R0.
/// </summary>
public sealed record BranchScheduleDto(
    Guid BranchId,
    string Name,
    string? NameKn,
    int Version,
    IReadOnlyList<RegularHoursDto> RegularHours,
    IReadOnlyList<ProviderSpecialHoursDto> SpecialHours,
    BranchLiveStatusDto? LiveStatus,
    string LiveStatusTag,
    bool? IsOpenNow,
    DateTimeOffset? UntilClosingEndsAt);

/// <summary>
/// Reads <see cref="BranchScheduleDto"/> for a caller who may set the branch's live status (owner, or the branch's
/// manager: the same people who may edit its hours, ST-053 slice a1), else 404 (API-04.2). One repeatable-read
/// snapshot, so the schedule, the tag and open now describe one moment, read with the database's clock, the one a
/// set takes its times from (architect F4).
/// </summary>
public sealed class BranchScheduleReadService(IDbConnectionFactory database, BranchAccess access,
    BranchScheduleDependencies dependencies)
{
    public async Task<Result<BranchScheduleDto>> ReadAsync(Guid caller, Guid branchId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var snapshot = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var branch = await access.ReadAllowedAsync(connection, caller, branchId, ProviderPermissions.BranchStatusSet,
            ct);
        if (branch is null) return Result<BranchScheduleDto>.Fail(ProviderErrors.BranchNotFound);
        var business = await ProviderScope.BusinessAsync(connection, null, branch.BusinessId, BusinessLock.None, ct);
        var (now, hours) = await LiveStatusClosing.ReadHoursAsync(connection, null, branchId, ct);
        var schedule = await BranchSchedules.ReadAsync(connection, branchId, now, ct);
        await snapshot.CommitAsync(ct);
        // ReadAllowedAsync found the business in this snapshot, so it is there: a null check would be a branch no
        // test can reach, against the 100 % rule (architect NIT, declined).
        var isClosed = ProfileBuilder.IsClosed(business!.OperationalStatus);
        return Result<BranchScheduleDto>.Ok(new BranchScheduleDto(branch.Id, branch.Name, branch.NameKn,
            branch.Version, schedule.RegularHours, schedule.SpecialHours, schedule.LiveStatus, schedule.LiveStatusTag,
            hours.IsOpenAt(now, isClosed),
            isClosed ? null : LiveStatusClosing.EndOfOpenPeriod(hours, now, dependencies.Options.LiveStatus.MaxHours)));
    }
}
