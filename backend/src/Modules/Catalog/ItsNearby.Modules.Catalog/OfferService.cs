using System.Text.Json;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Catalog;

/// <summary>What <see cref="OfferService"/> needs besides the database and the branch check (CS-13).</summary>
public sealed record OfferDependencies(ICategoryRuleSource Rules, OfferPlanner Planner, CatalogOptions Options,
    IIdGenerator Ids, IClock Clock);

/// <summary>
/// An API-50.5 PATCH: who, which offer, the version they read (null without If-Match), and how to read the body, which
/// is read only once the caller is known to be allowed (S-1, S-11).
/// </summary>
public sealed record OfferPatch(Guid Caller, Guid OfferId, int? Version,
    Func<CancellationToken, Task<Result<JsonElement>>> ReadBody);

/// <summary>
/// Offers, slice 1 (ST-060 design §9, §20): create a draft, read, list and patch. Every call checks the caller's
/// permission on the branch first, on a short unlocked read, before the body is looked at (S-1; architect lesson "on a
/// resource id, check permission before anything else answers"). A write then takes the business <c>FOR SHARE</c>,
/// the branch <c>FOR NO KEY UPDATE</c> and the offer <c>FOR NO KEY UPDATE</c> (§14), checks again on the locked rows,
/// and stores the offer, its item and its histories in one transaction (CS-47). No external call is made inside it.
/// </summary>
public sealed class OfferService(IDbConnectionFactory database, ICatalogBranchAccess access,
    OfferDependencies dependencies)
{
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 50;
    private const int MaxQueryLength = 60;

    private CatalogOptions Options => dependencies.Options;

    /// <summary>The first check of a create, made by the endpoint before the Idempotency-Key is looked at.</summary>
    public async Task<bool> MayEditBranchAsync(Guid caller, Guid branchId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        return await access.CheckAsync(connection, caller, branchId, ProviderPermissions.CatalogOfferEdit, ct)
            is not null;
    }

    /// <summary>API-50.4: a DRAFT offer (slice 1; publishing comes with slice 2).</summary>
    public async Task<Result<ProviderOfferDto>> CreateAsync(Guid caller, JsonElement body, CancellationToken ct)
    {
        var request = Checked(OfferInputReader.ForCreate(body), isCreate: true);
        if (!request.IsSuccess) return Result<ProviderOfferDto>.Fail(request.Error);
        var input = request.Value.Input;
        var book = await dependencies.Rules.GetAsync(ct);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var write = new OfferWrite(connection, transaction, caller, dependencies.Clock.UtcNow);
        var branch = await LockBranchAsync(write, input.BranchId.Value!.Value, ct);
        if (!branch.IsSuccess) return Result<ProviderOfferDto>.Fail(branch.Error);
        var plan = await dependencies.Planner.PlanAsync(write, branch.Value.BusinessId, request.Value, book, ct);
        if (!plan.IsSuccess) return Result<ProviderOfferDto>.Fail(plan.Error);
        if (await OfferWrites.CountInBranchAsync(write, branch.Value.BranchId, ct) >= Options.MaxOffersPerBranch)
            return Result<ProviderOfferDto>.Fail(CatalogErrors.OfferLimitReached(Options.MaxOffersPerBranch));

        var ids = new OfferIds(dependencies.Ids.NewId(), branch.Value.BranchId, branch.Value.BusinessId,
            dependencies.Ids.NewId);
        var values = await ResolveAsync(write, ids, plan.Value, input, ct);
        if (!values.IsSuccess) return Result<ProviderOfferDto>.Fail(values.Error);
        await OfferWrites.InsertAsync(write, ids, values.Value, plan.Value.Confirmations, ct);
        await OfferWrites.RecordAsync(write, ids, values.Value, plan.Value.Confirmations, ct);
        await transaction.CommitAsync(ct);
        return await ReadDtoAsync(connection, ids.OfferId, branch.Value, ct);
    }

    /// <summary>The offer for those who may edit its branch, else 404 (API-04.2, S-1).</summary>
    public async Task<Result<ProviderOfferDto>> GetAsync(Guid caller, Guid offerId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var row = await OfferRows.ReadAsync(connection, null, offerId, branchId: null, ct);
        var branch = row is null ? null : await AllowedBranchAsync(connection, caller, row.Ownership, ct);
        return branch is null
            ? Result<ProviderOfferDto>.Fail(CatalogErrors.NotFound)
            : Result<ProviderOfferDto>.Ok(OfferDtos.From(row!, await FreshnessContextAsync(branch, ct)));
    }

    /// <summary>API-50.5 at the version the caller read; 404 to anyone else before 428, 400 or 412 (S-1).</summary>
    public async Task<Result<ProviderOfferDto>> UpdateAsync(OfferPatch patch, CancellationToken ct)
    {
        CatalogBranch? allowed;
        await using (var reading = await database.OpenAsync(ct))
            allowed = await AllowedBranchOfAsync(reading, patch.Caller, patch.OfferId, ct);
        if (allowed is null) return Result<ProviderOfferDto>.Fail(CatalogErrors.NotFound);
        if (patch.Version is not { } version) return Result<ProviderOfferDto>.Fail(CatalogErrors.PreconditionRequired);
        var body = await patch.ReadBody(ct);
        if (!body.IsSuccess) return Result<ProviderOfferDto>.Fail(body.Error);
        var request = Checked(OfferInputReader.ForPatch(body.Value), isCreate: false);
        if (!request.IsSuccess) return Result<ProviderOfferDto>.Fail(request.Error);
        var book = await dependencies.Rules.GetAsync(ct);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var write = new OfferWrite(connection, transaction, patch.Caller, dependencies.Clock.UtcNow);
        var branch = await LockBranchAsync(write, allowed.BranchId, ct);
        if (!branch.IsSuccess) return Result<ProviderOfferDto>.Fail(branch.Error);
        var current = await OfferRows.ReadAsync(connection, transaction, patch.OfferId, allowed.BranchId, ct);
        if (EditRefusal(current, version) is { } refusal) return Result<ProviderOfferDto>.Fail(refusal);
        var plan = await dependencies.Planner.PlanAsync(write, branch.Value.BusinessId,
            request.Value with { Current = current }, book, ct);
        if (!plan.IsSuccess) return Result<ProviderOfferDto>.Fail(plan.Error);

        var ids = new OfferIds(patch.OfferId, branch.Value.BranchId, branch.Value.BusinessId, dependencies.Ids.NewId);
        var values = await ResolveAsync(write, ids, plan.Value, request.Value.Input, ct, current);
        if (!values.IsSuccess) return Result<ProviderOfferDto>.Fail(values.Error);
        await OfferWrites.UpdateAsync(write, ids, values.Value, plan.Value.Confirmations, ct);
        await OfferWrites.RecordAsync(write, ids, values.Value, plan.Value.Confirmations, ct);
        await transaction.CommitAsync(ct);
        return await ReadDtoAsync(connection, patch.OfferId, branch.Value, ct);
    }

    /// <summary>API-50.3: a branch's offers, newest first, filtered (design §9.2).</summary>
    public async Task<Result<Page<ProviderOfferDto>>> ListAsync(Guid caller, Guid branchId, OfferListFilter filter,
        CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var branch = await access.CheckAsync(connection, caller, branchId, ProviderPermissions.CatalogOfferEdit, ct);
        if (branch is null) return Result<Page<ProviderOfferDto>>.Fail(CatalogErrors.NotFound);
        var query = QueryOf(branchId, filter);
        if (!query.IsSuccess) return Result<Page<ProviderOfferDto>>.Fail(query.Error);

        var pageSize = Math.Clamp(filter.Limit ?? DefaultPageSize, 1, MaxPageSize);
        var context = await FreshnessContextAsync(branch, ct);
        var rows = await OfferRows.ListAsync(connection,
            query.Value with { Take = filter.Freshness is null ? pageSize + 1 : null }, ct);
        var offers = rows.Select(row => OfferDtos.From(row, context))
            .Where(offer => OfferListFilters.Matches(offer, filter.Freshness)).Take(pageSize + 1).ToList();
        var items = offers.Take(pageSize).ToList();
        return Result<Page<ProviderOfferDto>>.Ok(new Page<ProviderOfferDto>(items,
            offers.Count > pageSize ? items[^1].Id.ToString() : null));
    }

    private Result<OfferRequest> Checked(Result<OfferInput> read, bool isCreate)
    {
        if (!read.IsSuccess) return Result<OfferRequest>.Fail(read.Error);
        var check = new FieldCheck(Options, dependencies.Clock.UtcNow);
        OfferListFilters.CheckShape(read.Value, isCreate, check);
        var fields = OfferFieldRules.Check(read.Value, check);
        if (!fields.IsSuccess) return Result<OfferRequest>.Fail(fields.Error);
        var batches = read.Value.Batches is { IsSet: true, Value: { } sent } ? BatchRules.Read(sent, check) : null;
        return check.Errors.Count == 0
            ? Result<OfferRequest>.Ok(new OfferRequest(fields.Value, batches, null))
            : Result<OfferRequest>.Fail(CatalogErrors.Invalid(check.Errors));
    }

    /// <summary>
    /// The locked check (design §10): still allowed, and, for a role holder, a VERIFIED and MANAGED business (S-14).
    /// A draft's creator is governed by the creator rule (S-13) instead.
    /// </summary>
    private async Task<Result<CatalogBranch>> LockBranchAsync(OfferWrite write, Guid branchId, CancellationToken ct)
    {
        var branch = await access.LockAsync(write.Connection, write.Transaction, write.Caller, branchId,
            ProviderPermissions.CatalogOfferEdit, ct);
        if (branch is null) return Result<CatalogBranch>.Fail(CatalogErrors.NotFound);
        return branch.IsDraftCreator || (branch.BusinessVerificationStatus == BusinessStates.Verified
                                         && branch.BusinessManagementStatus == BusinessStates.Managed)
            ? Result<CatalogBranch>.Ok(branch)
            : Result<CatalogBranch>.Fail(CatalogErrors.Unmanaged);
    }

    /// <summary>The offer's branch, from the offer's own row, if the caller may edit it (S-1); else null.</summary>
    private async Task<CatalogBranch?> AllowedBranchOfAsync(NpgsqlConnection connection, Guid caller, Guid offerId,
        CancellationToken ct)
    {
        var ownership = await OfferRows.OwnershipAsync(connection, offerId, ct);
        return ownership is null ? null : await AllowedBranchAsync(connection, caller, ownership, ct);
    }

    /// <summary>
    /// S-1: the branch and business come from the offer's row, and both must match what Provider says of the branch;
    /// an offer whose business is not its branch's answers as a missing one.
    /// </summary>
    private async Task<CatalogBranch?> AllowedBranchAsync(NpgsqlConnection connection, Guid caller,
        OfferOwnership ownership, CancellationToken ct)
    {
        var branch = await access.CheckAsync(connection, caller, ownership.BranchId,
            ProviderPermissions.CatalogOfferEdit, ct);
        return branch?.BusinessId == ownership.BusinessId ? branch : null;
    }

    /// <summary>
    /// Design §9.3: a REMOVED or vanished offer is 404, a stale version 412; SUSPENDED is moderation's (422), and in
    /// slice 1 only a DRAFT is edited here: a published offer's change needs EVT-15, which slice 2 brings.
    /// </summary>
    private static Error? EditRefusal(OfferRow? current, int version) => current switch
    {
        null => CatalogErrors.NotFound,
        _ when current.Version != version => CatalogErrors.VersionConflict,
        _ when current.Status != OfferStatuses.Draft => CatalogErrors.NotEditable,
        _ => null
    };

    /// <summary>
    /// After the branch limit: the item found or created (the item cap), then the 409s, the item's first (S-1: only
    /// ever about this business's own or a platform item), then the SKU's.
    /// </summary>
    private async Task<Result<OfferValues>> ResolveAsync(OfferWrite write, OfferIds ids, OfferPlan plan,
        OfferInput input, CancellationToken ct, OfferRow? current = null)
    {
        var item = plan.Item.Existing ?? await FindOrCreateAsync(write, plan.Item.ToFindOrCreate!, ct);
        if (item is null) return Result<OfferValues>.Fail(CatalogErrors.ItemLimitReached(Options.MaxItemsPerBusiness));
        var values = WithItem(plan.Values with { CatalogItemId = item.Id }, plan.Item, item, input);
        if (item.Id != current?.Item.Id
            && await OfferWrites.HasOfferForItemAsync(write, ids.BranchId, item.Id, current?.Id, ct))
            return Result<OfferValues>.Fail(CatalogErrors.Conflict("catalogItemId",
                "This branch already has an offer for this item."));
        if (values.Sku is { } sku && sku != current?.Sku
            && await OfferWrites.HasSkuAsync(write, ids.BranchId, sku, current?.Id, ct))
            return Result<OfferValues>.Fail(CatalogErrors.Conflict("sku", "Another offer here has this SKU."));
        return Result<OfferValues>.Ok(values);
    }

    /// <summary>The business's item with the key, or a new one under the item cap (S-5); null over the cap.</summary>
    private async Task<ItemRow?> FindOrCreateAsync(OfferWrite write, NewItem item, CancellationToken ct)
    {
        if (await OfferRows.OwnItemAsync(write.Connection, write.Transaction, item.BusinessId, item.IdentityKey, ct)
            is { } found)
            return found;
        if (await OfferWrites.CountItemsAsync(write, item.BusinessId, ct) >= Options.MaxItemsPerBusiness) return null;
        await OfferWrites.InsertItemAsync(write, item, ct);
        return await OfferRows.OwnItemAsync(write.Connection, write.Transaction, item.BusinessId, item.IdentityKey,
            ct);
    }

    /// <summary>
    /// §9.1: when the item found has another name than the one sent, the offer keeps the sent name as its title
    /// override (and the Kannada likewise), unless the body set the override itself.
    /// </summary>
    private static OfferValues WithItem(OfferValues values, ItemChoice choice, ItemRow item, OfferInput input) =>
        values with
        {
            TitleOverride = !input.TitleOverride.IsSet && choice.Name is { } name && name != item.CanonicalName
                ? name
                : values.TitleOverride,
            TitleOverrideKn = !input.TitleOverrideKn.IsSet && choice.NameKn is { } nameKn
                                                            && nameKn != item.CanonicalNameKn
                ? nameKn
                : values.TitleOverrideKn
        };

    private static Result<OfferListQuery> QueryOf(Guid branchId, OfferListFilter filter)
    {
        Guid? before = null;
        if (filter.Cursor is not null)
        {
            if (!Guid.TryParse(filter.Cursor, out var parsed))
                return Result<OfferListQuery>.Fail(CatalogErrors.InvalidCursor);
            before = parsed;
        }
        var errors = OfferListFilters.Check(filter, MaxQueryLength);
        return errors.Count > 0
            ? Result<OfferListQuery>.Fail(CatalogErrors.Invalid(errors))
            : Result<OfferListQuery>.Ok(new OfferListQuery(branchId, filter.Status,
                filter.Query is { } text ? OfferListFilters.ContainsPattern(text) : null, before, null));
    }

    private async Task<FreshnessContext> FreshnessContextAsync(CatalogBranch branch, CancellationToken ct) =>
        new(await dependencies.Rules.GetAsync(ct), dependencies.Clock.UtcNow,
            branch.BusinessManagementStatus != BusinessStates.Unmanaged);

    /// <summary>The offer just written, read after the commit on the same connection.</summary>
    private async Task<Result<ProviderOfferDto>> ReadDtoAsync(NpgsqlConnection connection, Guid offerId,
        CatalogBranch branch, CancellationToken ct)
    {
        var row = (await OfferRows.ReadAsync(connection, null, offerId, branch.BranchId, ct))!;
        return Result<ProviderOfferDto>.Ok(OfferDtos.From(row, await FreshnessContextAsync(branch, ct)));
    }
}
