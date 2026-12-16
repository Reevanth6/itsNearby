using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>What <see cref="BranchService"/> needs besides its stores (CS-13: four parameters at most).</summary>
public sealed record BranchDependencies(IIdGenerator Ids, IClock Clock, ShopLocationOptions Options,
    PrivateAddresses PrivateAddresses);

/// <summary>An API-40.7 PATCH: who, which branch, the version they read, and the change.</summary>
public sealed record BranchUpdate(Guid Caller, Guid BranchId, int Version, UpdateBranchRequest Request);

/// <summary>
/// A plan with its storefront point found before the transaction (no external call inside one, architect review
/// ST-051 §11): the GPS point or the server's geocode, and the geocode of the typed address to compare a GPS point
/// with (security review ST-051 S-2).
/// </summary>
public sealed record LocatedPlan(BranchPlan Plan, GeoPoint? Point, GeoPoint? GeocodedAddress, Guid? LocalityId);

/// <summary>
/// Branches (ST-051 slice 1: API-40.6, API-40.7; design §3–§5, §13). A write first checks the caller's permission on a
/// short read, so nobody else learns a branch exists from a validation error or makes the geocoder work for them
/// (API-04.2, security S-5). Then it checks the request and finds the point, holding no connection while the
/// geocoder answers. Then it locks the business, then the branch (architect review §11, CS-45), checks the permission
/// again on the locked rows, and checks the location in the same transaction, so two saves can't both pass the
/// branch or change limit. A DRAFT branch is never public; the events a published branch's changes need come with
/// publishing (slice 4).
/// </summary>
public sealed class BranchService(IDbConnectionFactory database, ProviderScope scope, AddressGeocoder geocoder,
    BranchDependencies dependencies)
{
    private ShopLocationOptions Options => dependencies.Options;

    public async Task<Result<ProviderBranchDto>> CreateAsync(Guid caller, CreateBranchRequest request,
        CancellationToken ct)
    {
        if (request.BusinessId is { } businessId && !await MayAddBranchesAsync(caller, businessId, ct))
            return Result<ProviderBranchDto>.Fail(ProviderErrors.BranchNotFound);
        var plan = BranchRequestRules.ForCreate(request, Options);
        if (!plan.IsSuccess) return Result<ProviderBranchDto>.Fail(plan.Error);
        var located = await LocateAsync(caller, plan.Value, ct);
        if (!located.IsSuccess) return Result<ProviderBranchDto>.Fail(located.Error);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var business = await ProviderScope.BusinessAsync(connection, transaction, request.BusinessId!.Value,
            BusinessLock.ForUpdate, ct);
        if (business is null || !await scope.AllowsAsync(connection, transaction,
                new ScopeCheck(caller, business, null, ProviderPermissions.BusinessProfileEdit), ct))
            return Result<ProviderBranchDto>.Fail(ProviderErrors.BranchNotFound);
        if (await BranchRows.CountAsync(connection, transaction, business.Id, ct) >= Options.MaxBranchesPerBusiness)
            return Result<ProviderBranchDto>.Fail(ProviderErrors.BranchLimitReached(Options.MaxBranchesPerBusiness));

        var branchId = dependencies.Ids.NewId();
        var write = new BranchWrite(connection, transaction, branchId, caller);
        var placed = await PlaceAsync(write, located.Value, before: null, ct);
        if (!placed.IsSuccess) return Result<ProviderBranchDto>.Fail(placed.Error);
        await InsertAsync(write, business.Id, located.Value, ct);
        await WriteLocationAsync(write, placed.Value, ct);
        if (located.Value.Plan.PrivateAddress is { } address)
            await dependencies.PrivateAddresses.SaveAsync(connection, transaction, branchId, address, ct);
        await transaction.CommitAsync(ct);
        return Result<ProviderBranchDto>.Ok(await ReadDtoAsync(connection, branchId, ct));
    }

    /// <summary>API-40.7 GET: the branch for those who may edit it, else 404 (API-04.2).</summary>
    public async Task<Result<ProviderBranchDto>> GetAsync(Guid caller, Guid branchId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        return await ReadAllowedAsync(connection, caller, branchId, ct) is null
            ? Result<ProviderBranchDto>.Fail(ProviderErrors.BranchNotFound)
            : Result<ProviderBranchDto>.Ok(await ReadDtoAsync(connection, branchId, ct));
    }

    /// <summary>API-40.7 PATCH at the version the caller read (If-Match).</summary>
    public async Task<Result<ProviderBranchDto>> UpdateAsync(BranchUpdate update, CancellationToken ct)
    {
        BranchRow? current;
        await using (var reading = await database.OpenAsync(ct))
            current = await ReadAllowedAsync(reading, update.Caller, update.BranchId, ct);
        if (current is null) return Result<ProviderBranchDto>.Fail(ProviderErrors.BranchNotFound);
        var plan = BranchRequestRules.ForUpdate(update.Request, current.BeforePatch(), Options);
        if (!plan.IsSuccess) return Result<ProviderBranchDto>.Fail(plan.Error);
        var located = await LocateAsync(update.Caller, plan.Value, ct);
        if (!located.IsSuccess) return Result<ProviderBranchDto>.Fail(located.Error);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var locked = await LockForUpdateAsync(connection, transaction, update, current.BusinessId, ct);
        if (!locked.IsSuccess) return Result<ProviderBranchDto>.Fail(locked.Error);
        var write = new BranchWrite(connection, transaction, update.BranchId, update.Caller);
        var placed = await PlaceAsync(write, located.Value, locked.Value, ct);
        if (!placed.IsSuccess) return Result<ProviderBranchDto>.Fail(placed.Error);
        await UpdateTextsAsync(write, located.Value, ct);
        await WriteLocationAsync(write, placed.Value, ct);
        if (located.Value.Plan.PrivateAddress is { } address)
            await dependencies.PrivateAddresses.SaveAsync(connection, transaction, update.BranchId, address, ct);
        await transaction.CommitAsync(ct);
        return Result<ProviderBranchDto>.Ok(await ReadDtoAsync(connection, update.BranchId, ct));
    }

    /// <summary>The first check of a create, unlocked; the transaction checks again on the locked business.</summary>
    private async Task<bool> MayAddBranchesAsync(Guid caller, Guid businessId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var business = await ProviderScope.BusinessAsync(connection, null, businessId, BusinessLock.None, ct);
        return business is not null && await scope.AllowsAsync(connection, null,
            new ScopeCheck(caller, business, null, ProviderPermissions.BusinessProfileEdit), ct);
    }

    /// <summary>The branch, unlocked, if the caller may edit it; else null, the caller's 404.</summary>
    private async Task<BranchRow?> ReadAllowedAsync(NpgsqlConnection connection, Guid caller, Guid branchId,
        CancellationToken ct)
    {
        var branch = await BranchRows.ReadAsync(connection, null, branchId, ct);
        var business = branch is null
            ? null
            : await ProviderScope.BusinessAsync(connection, null, branch.BusinessId, BusinessLock.None, ct);
        return business is not null && await scope.AllowsAsync(connection, null,
            new ScopeCheck(caller, business, branchId, ProviderPermissions.BranchProfileEdit), ct)
            ? branch
            : null;
    }

    // Business first, then branch (CS-45); FOR SHARE on the business, so patches to sibling branches run side by side.
    private async Task<Result<BranchRow>> LockForUpdateAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, BranchUpdate update, Guid businessId, CancellationToken ct)
    {
        var business = await ProviderScope.BusinessAsync(connection, transaction, businessId, BusinessLock.ForShare,
            ct);
        var branch = await BranchRows.ReadAsync(connection, transaction, update.BranchId, ct);
        if (business is null || branch is null || !await scope.AllowsAsync(connection, transaction,
                new ScopeCheck(update.Caller, business, branch.Id, ProviderPermissions.BranchProfileEdit), ct))
            return Result<BranchRow>.Fail(ProviderErrors.BranchNotFound);
        return branch.Version == update.Version
            ? Result<BranchRow>.Ok(branch)
            : Result<BranchRow>.Fail(ProviderErrors.BranchVersionConflict);
    }

    /// <summary>
    /// Before the transaction: the named locality and a service-area provider's locality on a short connection, then
    /// the storefront point (GPS, or the server's geocode of the address) with no connection held.
    /// </summary>
    private async Task<Result<LocatedPlan>> LocateAsync(Guid caller, BranchPlan plan, CancellationToken ct)
    {
        LocalityForAddress? locality = null;
        await using (var connection = await database.OpenAsync(ct))
        {
            if (plan.LocalityId is { } localityId
                && (locality = await AddressGeocoder.LocalityAsync(connection, localityId, ct)) is null)
                return Result<LocatedPlan>.Fail(ProviderErrors.Validation("No such locality."));
            if (plan.PrivateAddress is { Lat: { } lat, Lon: { } lon })
                return await LocalityOfPrivatePointAsync(connection, plan, new GeoPoint(lat, lon), ct);
        }
        if (plan.PublicLocation is not { } location)
            return Result<LocatedPlan>.Ok(new LocatedPlan(plan, null, null, plan.LocalityId));

        var geocode = await geocoder.GeocodeAsync(
            new AddressToGeocode(caller, location.AddressText, locality!, plan.Texts.Pincode), ct);
        if (location.GpsPoint is { } gps)
            return Result<LocatedPlan>.Ok(new LocatedPlan(plan, gps, geocode.Point, plan.LocalityId));
        if (geocode.IsOverLimit)
            return Result<LocatedPlan>.Fail(ProviderErrors.GeocodeLimitReached(Options.GeocodeRequestsPerUserPerDay));
        if (!geocode.IsAvailable) return Result<LocatedPlan>.Fail(ProviderErrors.GeocoderUnavailable);
        // Nothing found: the locality's centre, shown as approximate until the owner confirms by GPS (01 §4.4).
        var point = geocode.Point ?? new GeoPoint(locality!.Lat, locality.Lon);
        return Result<LocatedPlan>.Ok(new LocatedPlan(plan, point, null, plan.LocalityId));
    }

    private static async Task<Result<LocatedPlan>> LocalityOfPrivatePointAsync(NpgsqlConnection connection,
        BranchPlan plan, GeoPoint privatePoint, CancellationToken ct) =>
        // The owner's pick wins; the point must still lie in the service region (DB-02.3).
        await BranchRows.LocalityOfPrivatePointAsync(connection, privatePoint, ct) is { } localityId
            ? Result<LocatedPlan>.Ok(new LocatedPlan(plan, null, null, plan.LocalityId ?? localityId))
            : Result<LocatedPlan>.Fail(ProviderErrors.CoverageOutsideServiceRegion);

    /// <summary>The new storefront point's checks, in the transaction (design §5, §13); none if it stays.</summary>
    private async Task<Result<PlacedLocation?>> PlaceAsync(BranchWrite write, LocatedPlan located, BranchRow? before,
        CancellationToken ct)
    {
        if (located is not { Point: { } point, Plan.PublicLocation: { } location })
            return Result<PlacedLocation?>.Ok(null);
        var facts = await LocationChecks.FactsAsync(write.Connection, write.Transaction,
            new LocationQuestion(point, located.GeocodedAddress, before?.Id, located.LocalityId!.Value), Options, ct);
        if (!facts.IsInRegion) return Result<PlacedLocation?>.Fail(ProviderErrors.CoverageOutsideServiceRegion);
        var isPublished = before?.IsPublished == true;
        var reason = LocationChecks.ReviewReasonOf(facts, location.Source, isPublished, Options);
        return Result<PlacedLocation?>.Ok(new PlacedLocation(point, location, reason,
            IsPending: isPublished && reason is not null, IsChange: before is not null, facts.MetresMoved));
    }

    private static Task InsertAsync(BranchWrite write, Guid businessId, LocatedPlan located, CancellationToken ct) =>
        write.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.branches (id, business_id, name, name_kn, location_type, locality_id, pincode,
              status)
            VALUES (@branchId, @businessId, @Name, @NameKn, @locationType, @localityId, @Pincode, 'DRAFT')
            """, new
        {
            branchId = write.BranchId,
            businessId,
            located.Plan.Texts.Name,
            located.Plan.Texts.NameKn,
            locationType = located.Plan.LocationType,
            localityId = located.LocalityId,
            located.Plan.Texts.Pincode
        }, write.Transaction, cancellationToken: ct));

    private static Task UpdateTextsAsync(BranchWrite write, LocatedPlan located, CancellationToken ct) =>
        write.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.branches
            SET name = @Name, name_kn = @NameKn, locality_id = @localityId, pincode = @Pincode
            WHERE id = @branchId
            """, new
        {
            branchId = write.BranchId,
            located.Plan.Texts.Name,
            located.Plan.Texts.NameKn,
            localityId = located.LocalityId,
            located.Plan.Texts.Pincode
        }, write.Transaction, cancellationToken: ct));

    private Task WriteLocationAsync(BranchWrite write, PlacedLocation? placed, CancellationToken ct) =>
        placed is null ? Task.CompletedTask : BranchLocationWrites.WriteAsync(write, placed, dependencies, ct);

    private async Task<ProviderBranchDto> ReadDtoAsync(NpgsqlConnection connection, Guid branchId,
        CancellationToken ct)
    {
        var branch = (await BranchRows.ReadAsync(connection, null, branchId, ct))!;
        var privateAddress = branch.LocationType == LocationTypes.ServiceAreaOnly
            ? await dependencies.PrivateAddresses.ReadAsync(connection, branchId, ct)
            : null;
        return branch.ToDto(privateAddress);
    }
}
