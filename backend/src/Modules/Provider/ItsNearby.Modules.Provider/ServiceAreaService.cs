using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>An API-40.8 PUT: who, which branch, the version they read, and the whole new set.</summary>
public sealed record ServiceAreaUpdate(BranchVersionedWrite Write, SetServiceAreasRequest Request);

/// <summary>What <see cref="ServiceAreaService"/> needs besides its stores (CS-13).</summary>
public sealed record ServiceAreaDependencies(IIdGenerator Ids, ServiceAreaOptions Options, BranchEventWriter Events);

/// <summary>
/// A branch's service areas (ST-051 slice 3: API-40.8; design §15.1, §15.2). The permission is checked first on a short
/// read, so nobody else learns from a validation error that the branch exists (API-04.2); then the request and its
/// localities; then, in one transaction, the business and the branch are locked (CS-45), the permission and version
/// checked again, each area clipped and measured, and the set replaced, with <c>BranchUpdated</c> when the branch
/// is public (design §16.2). A branch's location type never changes after
/// it is created (API-40.7), so the rules checked on the first read still hold under the lock.
/// </summary>
public sealed class ServiceAreaService(IDbConnectionFactory database, BranchAccess access,
    ServiceAreaDependencies dependencies)
{
    private const int SummaryDecimals = 1;

    private ServiceAreaOptions Options => dependencies.Options;

    public async Task<Result<BranchServiceAreasDto>> SetAsync(ServiceAreaUpdate update, CancellationToken ct)
    {
        var checkedSet = await CheckAsync(update, ct);
        return checkedSet.IsSuccess
            ? await ReplaceAsync(update.Write, checkedSet.Value, ct)
            : Result<BranchServiceAreasDto>.Fail(checkedSet.Error);
    }

    /// <summary>Before the transaction, on a short connection: the permission, the request, its localities.</summary>
    private async Task<Result<CheckedAreas>> CheckAsync(ServiceAreaUpdate update, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var current = await access.ReadAllowedAsync(connection, update.Write.Caller, update.Write.BranchId,
            ProviderPermissions.BranchProfileEdit, ct);
        if (current is null) return Result<CheckedAreas>.Fail(ProviderErrors.BranchNotFound);
        var planned = ServiceAreaRules.Check(update.Request, current.LocationType, Options);
        if (!planned.IsSuccess) return Result<CheckedAreas>.Fail(planned.Error);
        var localityError = await LocalityErrorAsync(connection, planned.Value, ct);
        return localityError is null
            ? Result<CheckedAreas>.Ok(new CheckedAreas(current, planned.Value))
            : Result<CheckedAreas>.Fail(localityError);
    }

    /// <summary>07 SQ-8: each named locality exists (else 400) and has a mapped boundary (else 422).</summary>
    private static async Task<Error?> LocalityErrorAsync(NpgsqlConnection connection,
        IReadOnlyList<PlannedArea> planned, CancellationToken ct)
    {
        if (planned.OfType<PlannedLocalities>().FirstOrDefault() is not { } named) return null;
        var found = await ServiceAreaWrites.LocalitiesAsync(connection, named.LocalityIds, ct);
        if (found.Count != named.LocalityIds.Count)
            return ProviderErrors.Validation("localityIds names a locality that doesn't exist.");
        return found.FirstOrDefault(locality => !locality.HasBoundary) is { } missing
            ? ProviderErrors.LocalityBoundaryMissing(missing.Name)
            : null;
    }

    private async Task<Result<BranchServiceAreasDto>> ReplaceAsync(BranchVersionedWrite versioned,
        CheckedAreas checkedSet, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var locked = await access.LockAsync(connection, transaction, BranchLockRequest.Shared(versioned,
            checkedSet.Current.BusinessId, ProviderPermissions.BranchProfileEdit), ct);
        if (!locked.IsSuccess) return Result<BranchServiceAreasDto>.Fail(locked.Error);
        var write = new BranchWrite(connection, transaction, versioned.BranchId, versioned.Caller);
        var measured = new List<MeasuredArea>();
        foreach (var area in checkedSet.Planned)
        {
            var clipped = await ServiceAreaWrites.MeasureAsync(write, locked.Value.Branch, area, Options, ct);
            if (!clipped.IsSuccess) return Result<BranchServiceAreasDto>.Fail(clipped.Error);
            measured.Add(clipped.Value);
        }
        var version = await ServiceAreaWrites.ReplaceAsync(write, measured, dependencies.Ids, ct);
        if (locked.Value.Branch.IsPublished)
            await dependencies.Events.WriteUpdatedAsync(write, new BranchChange(locked.Value.Business.Id,
                [BranchChangedFields.ServiceAreas], locked.Value.Branch.Status, version), ct);
        var areaKm2 = await ServiceAreaWrites.AreaKm2Async(write, Options, ct);
        var areas = await ServiceAreaWrites.ReadAsync(connection, transaction, locked.Value.Branch, ct);
        await transaction.CommitAsync(ct);
        var summary = new CoverageSummaryDto(measured.Any(area => area.IsTrimmed),
            Math.Round(areaKm2, SummaryDecimals));
        return Result<BranchServiceAreasDto>.Ok(new BranchServiceAreasDto(areas, summary, version));
    }

    private sealed record CheckedAreas(BranchRow Current, IReadOnlyList<PlannedArea> Planned);
}
