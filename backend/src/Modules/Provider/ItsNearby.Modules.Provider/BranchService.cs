using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>What <see cref="BranchService"/> needs besides its stores (CS-13: four parameters at most).</summary>
public sealed record BranchDependencies(IIdGenerator Ids, IClock Clock, ShopLocationOptions Options,
    BranchWriters Writers);

/// <summary>The private address's sealed store, and <c>BranchUpdated</c> for a published branch's patch.</summary>
public sealed record BranchWriters(PrivateAddresses PrivateAddresses, BranchEventWriter Events);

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
/// branch or change limit. A DRAFT branch is never public; a published branch's patch sends <c>BranchUpdated</c>
/// naming the public fields it changed (design §16.2).
/// </summary>
public sealed class BranchService(IDbConnectionFactory database, BranchAccess access, AddressGeocoder geocoder,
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
        if (business is null || !await access.Scope.AllowsAsync(connection, transaction,
                new ScopeCheck(caller, business, null, ProviderPermissions.BusinessProfileEdit), ct))
            return Result<ProviderBranchDto>.Fail(ProviderErrors.BranchNotFound);
        if (business.IsSuspended) return Result<ProviderBranchDto>.Fail(ProviderErrors.Suspended);
        if (await BranchRows.CountAsync(connection, transaction, business.Id, ct) >= Options.MaxBranchesPerBusiness)
            return Result<ProviderBranchDto>.Fail(ProviderErrors.BranchLimitReached(Options.MaxBranchesPerBusiness));

        var branchId = dependencies.Ids.NewId();
        var write = new BranchWrite(connection, transaction, branchId, caller);
        var placed = await PlaceAsync(write, located.Value, before: null, ct);
        if (!placed.IsSuccess) return Result<ProviderBranchDto>.Fail(placed.Error);
        await InsertAsync(write, business.Id, located.Value, ct);
        if (placed.Value is not null)
            await BranchLocationWrites.WriteAsync(write, FieldsWriteOf(business.Id, located.Value, placed.Value),
                dependencies, ct);
        await TextHolds.CheckAsync(connection, transaction, ProviderTexts.Branches, [branchId], ct);
        if (located.Value.Plan.PrivateAddress is { } address)
            await dependencies.Writers.PrivateAddresses.SaveAsync(connection, transaction, branchId, address, ct);
        await transaction.CommitAsync(ct);
        return Result<ProviderBranchDto>.Ok(await ReadDtoAsync(connection, branchId, ct));
    }

    /// <summary>API-40.7 GET: the branch for those who may edit it, else 404 (API-04.2).</summary>
    public async Task<Result<ProviderBranchDto>> GetAsync(Guid caller, Guid branchId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        return await access.ReadAllowedAsync(connection, caller, branchId, ProviderPermissions.BranchProfileEdit, ct)
            is null
            ? Result<ProviderBranchDto>.Fail(ProviderErrors.BranchNotFound)
            : Result<ProviderBranchDto>.Ok(await ReadDtoAsync(connection, branchId, ct));
    }

    /// <summary>API-40.7 PATCH at the version the caller read (If-Match).</summary>
    public async Task<Result<ProviderBranchDto>> UpdateAsync(BranchUpdate update, CancellationToken ct)
    {
        BranchRow? current;
        await using (var reading = await database.OpenAsync(ct))
            current = await access.ReadAllowedAsync(reading, update.Caller, update.BranchId,
                ProviderPermissions.BranchProfileEdit, ct);
        if (current is null) return Result<ProviderBranchDto>.Fail(ProviderErrors.BranchNotFound);
        var plan = BranchRequestRules.ForUpdate(update.Request, current.BeforePatch(), Options);
        if (!plan.IsSuccess) return Result<ProviderBranchDto>.Fail(plan.Error);
        var located = await LocateAsync(update.Caller, plan.Value, ct);
        if (!located.IsSuccess) return Result<ProviderBranchDto>.Fail(located.Error);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var locked = await access.LockAsync(connection, transaction, BranchLockRequest.Shared(
            new BranchVersionedWrite(update.Caller, update.BranchId, update.Version), current.BusinessId,
            ProviderPermissions.BranchProfileEdit), ct);
        if (!locked.IsSuccess) return Result<ProviderBranchDto>.Fail(locked.Error);
        var write = new BranchWrite(connection, transaction, update.BranchId, update.Caller);
        var placed = await PlaceAsync(write, located.Value, locked.Value.Branch, ct);
        if (!placed.IsSuccess) return Result<ProviderBranchDto>.Fail(placed.Error);
        // One UPDATE of the branch, so its version moves once (design §31, architect F11).
        await BranchLocationWrites.WriteAsync(write,
            FieldsWriteOf(locked.Value.Business.Id, located.Value, placed.Value), dependencies, ct);
        await TextHolds.CheckAsync(connection, transaction, ProviderTexts.Branches, [update.BranchId], ct);
        var areasFollowed = await ServiceAreaWrites.FollowAnchorAsync(write, ct) > 0;
        if (located.Value.Plan.PrivateAddress is { } address)
            await dependencies.Writers.PrivateAddresses.SaveAsync(connection, transaction, update.BranchId, address,
                ct);
        if (locked.Value.Branch.IsPublished) await WriteUpdatedAsync(write, locked.Value, areasFollowed, ct);
        await transaction.CommitAsync(ct);
        return Result<ProviderBranchDto>.Ok(await ReadDtoAsync(connection, update.BranchId, ct));
    }

    /// <summary>
    /// <c>BranchUpdated</c> for a published branch's patch (design §16.2): the public fields that changed, compared on
    /// the row as it now is; a patch of the private address alone names none, so nothing is sent.
    /// </summary>
    private async Task WriteUpdatedAsync(BranchWrite write, LockedBranch locked, bool areasFollowed,
        CancellationToken ct)
    {
        var after = (await BranchRows.ReadAsync(write.Connection, write.Transaction, write.BranchId, ct))!;
        var changed = BranchEventWriter.ChangedByPatch(locked.Branch, after, areasFollowed);
        await dependencies.Writers.Events.WriteUpdatedAsync(write,
            new BranchChange(locked.Business.Id, changed, after.Status, after.Version), ct);
    }

    /// <summary>The first check of a create, unlocked; the transaction checks again on the locked business.</summary>
    private async Task<bool> MayAddBranchesAsync(Guid caller, Guid businessId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var business = await ProviderScope.BusinessAsync(connection, null, businessId, BusinessLock.None, ct);
        return business is not null && await access.Scope.AllowsAsync(connection, null,
            new ScopeCheck(caller, business, null, ProviderPermissions.BusinessProfileEdit), ct);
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
        // Design §31, architect F1: only a draft (or a new branch) stores a flagged point as its public one.
        var isDraft = before is null || before.IsDraft;
        var reason = LocationChecks.ReviewReasonOf(facts, location.Source, isDraft, Options);
        return Result<PlacedLocation?>.Ok(new PlacedLocation(point, location, reason,
            IsPending: !isDraft && reason is not null, IsChange: before is not null, facts.MetresMoved));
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

    private static BranchFieldsWrite FieldsWriteOf(Guid businessId, LocatedPlan located, PlacedLocation? placed) =>
        new(businessId, new BranchFields(located.Plan.Texts.Name, located.Plan.Texts.NameKn, located.LocalityId,
            located.Plan.Texts.Pincode), placed);

    /// <summary>The branch as its owner reads it, after a permission check made by the caller.</summary>
    internal async Task<ProviderBranchDto> ReadDtoAsync(NpgsqlConnection connection, Guid branchId,
        CancellationToken ct)
    {
        var branch = (await BranchRows.ReadAsync(connection, null, branchId, ct))!;
        var privateAddress = branch.LocationType == LocationTypes.ServiceAreaOnly
            ? await dependencies.Writers.PrivateAddresses.ReadAsync(connection, branchId, ct)
            : null;
        return branch.ToDto(privateAddress, await ServiceAreaWrites.ReadAsync(connection, null, branch, ct),
            await BranchContactService.ReadAsync(connection, null, branchId, ct),
            await BranchSchedules.ReadAsync(connection, branchId, dependencies.Clock.UtcNow, ct));
    }
}
