using System.Text.Json;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Catalog;

/// <summary>What the offer services need besides the database and the branch check (CS-13).</summary>
public sealed record OfferDependencies(ICategoryRuleSource Rules, OfferPlanner Planner, CatalogOptions Options,
    IIdGenerator Ids, IClock Clock, OfferRecorder Recorder);

/// <summary>
/// An API-50.5 PATCH: who, which offer, the version they read (null without If-Match), and how to read the body, which
/// is read only once the caller is known to be allowed (S-1, S-11).
/// </summary>
public sealed record OfferPatch(Guid Caller, Guid OfferId, int? Version,
    Func<CancellationToken, Task<Result<JsonElement>>> ReadBody);

/// <summary>An offer and the item it points at, as a create or a PATCH will store them.</summary>
public sealed record ResolvedOffer(OfferValues Values, ItemRow Item);

/// <summary>
/// Offers (ST-060 design §9, §20): create (a draft, or published at once), read, list and patch. Every call checks the
/// caller's permission on the branch first, on a short unlocked read, before the body is looked at (S-1). A write then
/// takes the business <c>FOR SHARE</c>, the branch <c>FOR NO KEY UPDATE</c> and the offer <c>FOR NO KEY UPDATE</c>
/// (§14), checks again on the locked rows, and stores the offer, its item, its histories and, for a published offer,
/// <c>OfferingChanged</c> in one transaction (CS-47). No external call is made inside it.
/// </summary>
public sealed class OfferService(IDbConnectionFactory database, OfferAccess access, OfferDependencies dependencies)
{
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 50;
    private const int MaxQueryLength = 60;

    private CatalogOptions Options => dependencies.Options;

    /// <summary>The first check of a create, made by the endpoint before the Idempotency-Key is looked at.</summary>
    public Task<bool> MayEditBranchAsync(Guid caller, Guid branchId, CancellationToken ct) =>
        access.MayUseBranchAsync(caller, branchId, ProviderPermissions.CatalogOfferEdit, ct);

    /// <summary>
    /// API-50.4: a DRAFT, or with <c>publish: true</c> a PUBLISHED offer once the publish checks pass (§8, §9.1); on
    /// a failed check nothing is created.
    /// </summary>
    public async Task<Result<ProviderOfferDto>> CreateAsync(Guid caller, JsonElement body, CancellationToken ct)
    {
        var request = Checked(OfferInputReader.ForCreate(body), isCreate: true);
        if (!request.IsSuccess) return Result<ProviderOfferDto>.Fail(request.Error);
        var input = request.Value.Input;
        var book = await dependencies.Rules.GetAsync(ct);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var write = new OfferWrite(connection, transaction, caller, dependencies.Clock.UtcNow);
        var branch = await access.LockAsync(write, input.BranchId.Value!.Value, ProviderPermissions.CatalogOfferEdit,
            ManagementRule.RequiresManaged, ct);
        if (!branch.IsSuccess) return Result<ProviderOfferDto>.Fail(branch.Error);
        var plan = await dependencies.Planner.PlanAsync(write, branch.Value, request.Value, book, ct);
        if (!plan.IsSuccess) return Result<ProviderOfferDto>.Fail(plan.Error);
        if (await OfferWrites.CountInBranchAsync(write, branch.Value.BranchId, ct) >= Options.MaxOffersPerBranch)
            return Result<ProviderOfferDto>.Fail(CatalogErrors.OfferLimitReached(Options.MaxOffersPerBranch));

        var ids = new OfferIds(dependencies.Ids.NewId(), branch.Value.BranchId, branch.Value.BusinessId,
            dependencies.Ids.NewId);
        var resolved = await ResolveAsync(write, ids, plan.Value, input, ct);
        if (!resolved.IsSuccess) return Result<ProviderOfferDto>.Fail(resolved.Error);
        if (input.Publish && PublishChecks.ErrorsOf(NewOfferFacts(write, resolved.Value, book, branch.Value))
                is { Count: > 0 } refused)
            return Result<ProviderOfferDto>.Fail(CatalogErrors.PublishBlocked(refused));
        await OfferWrites.InsertAsync(write, ids, resolved.Value.Values, plan.Value.Confirmations,
            input.Publish ? OfferStatuses.Published : OfferStatuses.Draft, ct);
        await OfferTextCheck.CheckAsync(write, ids.OfferId, ct);
        var created = await dependencies.Recorder.FinishAsync(write, ids, null, plan.Value.Confirmations, ct);
        await transaction.CommitAsync(ct);
        return Result<ProviderOfferDto>.Ok(OfferDtos.From(created, FreshnessContextOf(book, branch.Value)));
    }

    /// <summary>The offer for those who may edit its branch, else 404 (API-04.2, S-1).</summary>
    public async Task<Result<ProviderOfferDto>> GetAsync(Guid caller, Guid offerId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var row = await OfferRows.ReadAsync(connection, null, offerId, branchId: null, ct);
        var branch = row is null
            ? null
            : await access.BranchOfAsync(connection, caller, row.Ownership, ProviderPermissions.CatalogOfferEdit, ct);
        return branch is null
            ? Result<ProviderOfferDto>.Fail(CatalogErrors.NotFound)
            : Result<ProviderOfferDto>.Ok(OfferDtos.From(row!, await FreshnessContextAsync(branch, ct)));
    }

    /// <summary>
    /// API-50.5 at the version the caller read; 404 to anyone else before 428, 400 or 412 (S-1). A DRAFT, PUBLISHED,
    /// PAUSED or EXPIRED offer may be edited; a published one stays publishable and sends its event (§13.1).
    /// </summary>
    public async Task<Result<ProviderOfferDto>> UpdateAsync(OfferPatch patch, CancellationToken ct)
    {
        var allowed = await access.BranchOfOfferAsync(patch.Caller, patch.OfferId,
            ProviderPermissions.CatalogOfferEdit, ct);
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
        var branch = await access.LockAsync(write, allowed.BranchId, ProviderPermissions.CatalogOfferEdit,
            ManagementRule.RequiresManaged, ct);
        if (!branch.IsSuccess) return Result<ProviderOfferDto>.Fail(branch.Error);
        var current = await OfferRows.ReadAsync(connection, transaction, patch.OfferId, allowed.BranchId, ct);
        if (EditRefusal(current, version) is { } refusal) return Result<ProviderOfferDto>.Fail(refusal);
        var plan = await dependencies.Planner.PlanAsync(write, branch.Value,
            request.Value with { Current = current }, book, ct);
        if (!plan.IsSuccess) return Result<ProviderOfferDto>.Fail(plan.Error);

        var ids = new OfferIds(patch.OfferId, branch.Value.BranchId, branch.Value.BusinessId, dependencies.Ids.NewId);
        var resolved = await ResolveAsync(write, ids, plan.Value, request.Value.Input, ct, current);
        if (!resolved.IsSuccess) return Result<ProviderOfferDto>.Fail(resolved.Error);
        if (StockMissingOnPublished(write, current!, resolved.Value, book, branch.Value) is { } missing)
            return Result<ProviderOfferDto>.Fail(missing);
        await OfferWrites.UpdateAsync(write, ids, resolved.Value.Values, plan.Value.Confirmations, ct);
        await OfferTextCheck.CheckAsync(write, ids.OfferId, ct);
        var patched = await dependencies.Recorder.FinishAsync(write, ids, current, plan.Value.Confirmations, ct);
        await transaction.CommitAsync(ct);
        return Result<ProviderOfferDto>.Ok(OfferDtos.From(patched, FreshnessContextOf(book, branch.Value)));
    }

    /// <summary>
    /// API-50.3: a branch's offers, newest first, filtered (design §9.2; DEC-062). The <c>freshness</c> and
    /// <c>stockStatus</c> filters run in SQL on a page's rows, with the windows and stock rules of the branch's
    /// categories, read first (security code review C-7).
    /// </summary>
    public async Task<Result<Page<ProviderOfferDto>>> ListAsync(Guid caller, Guid branchId, OfferListFilter filter,
        CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var branch = await access.BranchAsync(connection, caller, branchId, ProviderPermissions.CatalogOfferEdit, ct);
        if (branch is null) return Result<Page<ProviderOfferDto>>.Fail(CatalogErrors.NotFound);
        var pageSize = Math.Clamp(filter.Limit ?? DefaultPageSize, 1, MaxPageSize);
        var query = QueryOf(branchId, filter, pageSize + 1);
        if (!query.IsSuccess) return Result<Page<ProviderOfferDto>>.Fail(query.Error);

        var context = await FreshnessContextAsync(branch, ct);
        var windows = filter.NeedsWindows
            ? OfferListFilters.WindowsOf(await OfferRows.CategoriesAsync(connection, branchId, ct), context.Rules)
            : null;
        var freshness = filter.Freshness is { } named
            ? new FreshnessQuery(named, context.Now, context.IsManaged, context.ManagementChangedAt)
            : null;
        var rows = await OfferRows.ListAsync(connection,
            query.Value with { Freshness = freshness, Windows = windows }, ct);
        var items = rows.Take(pageSize).Select(row => OfferDtos.From(row, context)).ToList();
        return Result<Page<ProviderOfferDto>>.Ok(new Page<ProviderOfferDto>(items,
            rows.Count > pageSize ? items[^1].Id.ToString() : null));
    }

    private Result<OfferRequest> Checked(Result<OfferInput> read, bool isCreate) =>
        Checked(read, isCreate, new FieldCheck(Options, dependencies.Clock.UtcNow));

    /// <summary>
    /// A body's fields on their own (design §4–§6), before the planner checks them against the category; a copy's too
    /// (§23.12).
    /// </summary>
    internal static Result<OfferRequest> Checked(Result<OfferInput> read, bool isCreate, FieldCheck check)
    {
        if (!read.IsSuccess) return Result<OfferRequest>.Fail(read.Error);
        OfferListFilters.CheckShape(read.Value, isCreate, check);
        var fields = OfferFieldRules.Check(read.Value, check);
        if (!fields.IsSuccess) return Result<OfferRequest>.Fail(fields.Error);
        var batches = read.Value.Batches is { IsSet: true, Value: { } sent } ? BatchRules.Read(sent, check) : null;
        return check.Errors.Count == 0
            ? Result<OfferRequest>.Ok(new OfferRequest(fields.Value, batches, null))
            : Result<OfferRequest>.Fail(CatalogErrors.Invalid(check.Errors));
    }

    /// <summary>
    /// Design §9.3: a REMOVED or vanished offer is 404, a stale version 412; SUSPENDED is moderation's (422).
    /// </summary>
    private static Error? EditRefusal(OfferRow? current, int version) => current switch
    {
        null => CatalogErrors.NotFound,
        _ when current.Version != version => CatalogErrors.VersionConflict,
        _ when current.Status == OfferStatuses.Suspended => CatalogErrors.Suspended,
        _ => null
    };

    /// <summary>
    /// A published offer stays publishable (owner Q8): a PATCH that would leave a stock-tracked product without a stock
    /// status is refused, as the publish check would refuse it.
    /// </summary>
    private static Error? StockMissingOnPublished(OfferWrite write, OfferRow current, ResolvedOffer patched,
        CategoryRuleBook book, CatalogBranch branch) =>
        current.Status == OfferStatuses.Published
        && PublishChecks.IsStockMissing(NewOfferFacts(write, patched, book, branch))
            ? CatalogErrors.Invalid([new FieldError("stockStatus", FieldCodes.Required,
                "A published offer of this category needs a stock status.")])
            : null;

    /// <summary>
    /// What the publish checks read of an offer as this write will store it: its price was just stated or kept, and
    /// a create or PATCH never publishes an EXPIRED offer, so no expiry is passed.
    /// </summary>
    private static PublishFacts NewOfferFacts(OfferWrite write, ResolvedOffer offer, CategoryRuleBook book,
        CatalogBranch branch) =>
        new(offer.Item.Kind, book.Find(offer.Item.CategoryId), offer.Values.Price.Type!, offer.Values.StockStatus,
            offer.Values.ValidUntil, write.Now, null, branch.IsDraftCreator, write.Now);

    /// <summary>
    /// After the branch limit: the item found or created (the item cap), then the 409s, the item's first (S-1: only
    /// ever about this business's own or a platform item), then the SKU's.
    /// </summary>
    private async Task<Result<ResolvedOffer>> ResolveAsync(OfferWrite write, OfferIds ids, OfferPlan plan,
        OfferInput input, CancellationToken ct, OfferRow? current = null)
    {
        var item = plan.Item.Existing ?? await FindOrCreateAsync(write, plan.Item.ToFindOrCreate!, ct);
        if (item is null)
            return Result<ResolvedOffer>.Fail(CatalogErrors.ItemLimitReached(Options.MaxItemsPerBusiness));
        var values = WithItem(plan.Values with { CatalogItemId = item.Id }, plan.Item, item, input);
        if (item.Id != current?.Item.Id
            && await OfferWrites.HasOfferForItemAsync(write, ids.BranchId, item.Id, current?.Id, ct))
            return Result<ResolvedOffer>.Fail(CatalogErrors.Conflict("catalogItemId",
                "This branch already has an offer for this item."));
        if (values.Sku is { } sku && sku != current?.Sku
            && await OfferWrites.HasSkuAsync(write, ids.BranchId, sku, current?.Id, ct))
            return Result<ResolvedOffer>.Fail(CatalogErrors.Conflict("sku", "Another offer here has this SKU."));
        return Result<ResolvedOffer>.Ok(new ResolvedOffer(values, item));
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

    private static Result<OfferListQuery> QueryOf(Guid branchId, OfferListFilter filter, int take)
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
                filter.Query is { } text ? OfferListFilters.ContainsPattern(text) : null, before, take)
            {
                CategoryId = filter.CategoryId is { } categoryId ? Guid.Parse(categoryId) : null,
                StockStatus = filter.StockStatus
            });
    }

    private async Task<FreshnessContext> FreshnessContextAsync(CatalogBranch branch, CancellationToken ct) =>
        FreshnessContextOf(await dependencies.Rules.GetAsync(ct), branch);

    private FreshnessContext FreshnessContextOf(CategoryRuleBook book, CatalogBranch branch) =>
        FreshnessContext.Of(book, dependencies.Clock.UtcNow, branch);
}
