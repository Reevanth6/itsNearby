using System.Text.Json;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Catalog;

/// <summary>An API-50.11 body, read: two distinct branches and the distinct offers to copy.</summary>
public sealed record OfferCopyRequest(Guid FromBranchId, Guid ToBranchId, IReadOnlyList<Guid> OfferIds);

/// <summary>The answer of a copy (API-50.11): the new drafts, in the order of <c>offerIds</c>.</summary>
public sealed record OfferCopyDto(IReadOnlyList<ProviderOfferDto> Items);

/// <summary>
/// The first check's verdict (design §23.12 item 2): both branches the caller's to edit and of one business, which
/// the transaction then expects; or refused, the 404.
/// </summary>
public sealed record OfferCopyAccess(bool IsAllowed, Guid? BusinessId)
{
    public static readonly OfferCopyAccess Refused = new(false, null);
}

/// <summary>
/// API-50.11, copy to branches (ST-060 design §23.12): each source becomes an independent DRAFT of the same item in the
/// target branch (CAT-01), with no confirmation, SKU or stock, built as the create it would be and checked by the same
/// rules, so a copy never stores what a create would refuse today. All or nothing, in one transaction that holds the
/// business <c>FOR SHARE</c>, both branches <c>FOR NO KEY UPDATE</c> in id order, the sources <c>FOR SHARE</c> and
/// their items <c>FOR KEY SHARE</c> (§14). Drafts send no event and catalog edits write no audit row (Q15).
/// </summary>
public sealed class OfferCopier(IDbConnectionFactory database, OfferAccess access, OfferDependencies dependencies)
{
    private static readonly Confirmations NoConfirmations = new(null, StatesStock: false, StatesServiceDetails: false);

    /// <summary>
    /// The first check, unlocked, on one connection (C-16), made before the Idempotency-Key or the body's shape: each
    /// branch id sent that is a uuid must be the caller's to edit, and the two of one business (S-1).
    /// </summary>
    public async Task<OfferCopyAccess> CheckAsync(Guid caller, Guid? fromBranchId, Guid? toBranchId,
        CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        Guid? businessId = null;
        foreach (var branchId in new[] { fromBranchId, toBranchId }.OfType<Guid>())
        {
            var branch = await access.BranchAsync(connection, caller, branchId, ProviderPermissions.CatalogOfferEdit,
                ct);
            if (branch is null || (businessId is { } known && known != branch.BusinessId))
                return OfferCopyAccess.Refused;
            businessId = branch.BusinessId;
        }
        return new OfferCopyAccess(true, businessId);
    }

    /// <summary>
    /// The copy, after the first check found both branches in <paramref name="businessId"/>. Refusals in §23.12
    /// item 4's order; the first that fails answers, naming all its offers, and nothing is written.
    /// </summary>
    public async Task<Result<OfferCopyDto>> CopyAsync(Guid caller, OfferCopyRequest request, Guid businessId,
        CancellationToken ct)
    {
        var book = await dependencies.Rules.GetAsync(ct);
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var write = new OfferWrite(connection, transaction, caller, dependencies.Clock.UtcNow);
        var target = await LockBranchesAsync(write, request, businessId, ct);
        if (!target.IsSuccess) return Result<OfferCopyDto>.Fail(target.Error);
        var copies = await PlanCopiesAsync(write, request, target.Value, book, ct);
        if (!copies.IsSuccess) return Result<OfferCopyDto>.Fail(copies.Error);
        if (await TargetRefusalAsync(write, target.Value, copies.Value, ct) is { } refusal)
            return Result<OfferCopyDto>.Fail(refusal);

        var written = await InsertAsync(write, target.Value, copies.Value, ct);
        await transaction.CommitAsync(ct);
        var context = FreshnessContext.Of(book, write.Now, target.Value);
        return Result<OfferCopyDto>.Ok(new OfferCopyDto(written.Select(row => OfferDtos.From(row, context)).ToList()));
    }

    /// <summary>
    /// Both branches locked in id order (each lock takes the business <c>FOR SHARE</c> first; the second asks again for
    /// a lock this transaction holds, which Postgres grants at once). Copy is the only path that locks two branches, so
    /// one order among copies is enough. Each must still be of the business the first check found, so no business row
    /// is locked after a branch row (§14); else 404.
    /// </summary>
    private async Task<Result<CatalogBranch>> LockBranchesAsync(OfferWrite write, OfferCopyRequest request,
        Guid businessId, CancellationToken ct)
    {
        CatalogBranch? target = null;
        foreach (var branchId in new[] { request.FromBranchId, request.ToBranchId }.Order())
        {
            var branch = await access.LockAsync(write, branchId, ProviderPermissions.CatalogOfferEdit,
                ManagementRule.RequiresManaged, ct);
            if (!branch.IsSuccess) return branch;
            if (branch.Value.BusinessId != businessId) return Result<CatalogBranch>.Fail(CatalogErrors.NotFound);
            if (branchId == request.ToBranchId) target = branch.Value;
        }
        return Result<CatalogBranch>.Ok(target!);
    }

    /// <summary>
    /// The sources, locked: every id an offer of the source branch and business (else 404, as a missing branch),
    /// none SUSPENDED or REMOVED (S-4), then each built as a create and checked by create's rules.
    /// </summary>
    private async Task<Result<IReadOnlyList<OfferValues>>> PlanCopiesAsync(OfferWrite write, OfferCopyRequest request,
        CatalogBranch target, CategoryRuleBook book, CancellationToken ct)
    {
        var sources = await OfferRows.SourcesAsync(write, new OfferOwnership(request.FromBranchId, target.BusinessId),
            request.OfferIds, ct);
        if (sources.Count != request.OfferIds.Count)
            return Result<IReadOnlyList<OfferValues>>.Fail(CatalogErrors.NotFound);
        var byId = sources.ToDictionary(source => source.Id);
        var ordered = request.OfferIds.Select(id => byId[id]).ToList();
        var states = StateErrors(ordered);
        if (states.Count > 0)
            return Result<IReadOnlyList<OfferValues>>.Fail(CatalogErrors.SourcesNotCopyable(states));

        var items = (await OfferRows.UsableItemsAsync(write, ordered.Select(source => source.Item.Id).ToList(),
            target.BusinessId, ct)).ToDictionary(item => item.Id);
        var errors = new List<FieldError>();
        var copies = new List<OfferValues>();
        foreach (var (source, index) in ordered.Select((source, index) => (source, index)))
        {
            var field = FieldOf(index);
            if (!items.TryGetValue(source.Item.Id, out var item))
            {
                errors.Add(new FieldError(field, FieldCodes.ItemNotAvailable, "This item can't be offered now."));
                continue;
            }
            var copy = await PlanCopyAsync(write, target, source, item, book, ct);
            if (copy.IsSuccess) copies.Add(copy.Value);
            else errors.AddRange(Named(field, copy.Error));
        }
        return errors.Count > 0
            ? Result<IReadOnlyList<OfferValues>>.Fail(CatalogErrors.CopiesRefused(errors))
            : Result<IReadOnlyList<OfferValues>>.Ok(copies);
    }

    /// <summary>
    /// One copy as the create it would be: its fields on their own, then the planner on the locked rows.
    /// </summary>
    private async Task<Result<OfferValues>> PlanCopyAsync(OfferWrite write, CatalogBranch target, OfferRow source,
        ItemRow item, CategoryRuleBook book, CancellationToken ct)
    {
        var check = new FieldCheck(dependencies.Options, write.Now);
        var request = OfferService.Checked(Result<OfferInput>.Ok(InputOf(source, target.BranchId, write.Now)),
            isCreate: true, check);
        if (!request.IsSuccess) return Result<OfferValues>.Fail(request.Error);
        var plan = await dependencies.Planner.PlanAsync(write, target,
            request.Value with { LockedItem = item }, book, ct);
        return plan.IsSuccess ? Result<OfferValues>.Ok(plan.Value.Values) : Result<OfferValues>.Fail(plan.Error);
    }

    /// <summary>
    /// What a copy keeps (design §23.12 item 6): the item, texts, price, attributes, batches, and a <c>validUntil</c>
    /// still ahead. Not the SKU, the stock or any confirmation: a branch's own facts.
    /// </summary>
    internal static OfferInput InputOf(OfferRow source, Guid targetBranchId, DateTimeOffset now) => new()
    {
        BranchId = Field<Guid?>.Sent(targetBranchId),
        CatalogItemId = Field<Guid?>.Sent(source.Item.Id),
        TitleOverride = Field<string?>.Sent(source.TitleOverride),
        TitleOverrideKn = Field<string?>.Sent(source.TitleOverrideKn),
        Description = Field<string?>.Sent(source.Description),
        DescriptionKn = Field<string?>.Sent(source.DescriptionKn),
        PriceType = Field<string?>.Sent(source.Price.Type),
        PriceAmount = Field<decimal?>.Sent(source.Price.Amount),
        PriceMaxAmount = Field<decimal?>.Sent(source.Price.MaxAmount),
        PriceUnit = Field<string?>.Sent(source.Price.Unit),
        PriceUnitKn = Field<string?>.Sent(source.Price.UnitKn),
        PriceMinHours = Field<int?>.Sent(source.Price.MinHours),
        MrpAmount = Field<decimal?>.Sent(source.Price.Mrp),
        Attributes = Field<JsonElement?>.Sent(JsonSerializer.Deserialize<JsonElement>(source.Attributes)),
        Batches = Field<JsonElement?>.Sent(JsonSerializer.Deserialize<JsonElement>(source.Batches)),
        ValidUntil = Field<DateTimeOffset?>.Sent(ValidUntilAhead(source.ValidUntil, now))
    };

    /// <summary>After the rules: items the target already offers (409), then the target's offer limit (422).</summary>
    private async Task<Error?> TargetRefusalAsync(OfferWrite write, CatalogBranch target,
        IReadOnlyList<OfferValues> copies, CancellationToken ct)
    {
        var offered = await OfferWrites.OfferedItemsAsync(write, target.BranchId,
            copies.Select(copy => copy.CatalogItemId).ToList(), ct);
        var conflicts = copies.Select((copy, index) => (copy, index))
            .Where(pair => offered.Contains(pair.copy.CatalogItemId))
            .Select(pair => new FieldError(FieldOf(pair.index), FieldCodes.AlreadyOffered,
                "This branch already has an offer for this item."))
            .ToList();
        if (conflicts.Count > 0) return CatalogErrors.AlreadyOffered(conflicts);
        var limit = dependencies.Options.MaxOffersPerBranch;
        return await OfferWrites.CountInBranchAsync(write, target.BranchId, ct) + copies.Count > limit
            ? CatalogErrors.OfferLimitReached(limit)
            : null;
    }

    /// <summary>The drafts, new ids in <c>offerIds</c> order, written by the caller (S-6), and read back.</summary>
    private async Task<IReadOnlyList<OfferRow>> InsertAsync(OfferWrite write, CatalogBranch target,
        IReadOnlyList<OfferValues> copies, CancellationToken ct)
    {
        var offerIds = new List<Guid>();
        foreach (var copy in copies)
        {
            var ids = new OfferIds(dependencies.Ids.NewId(), target.BranchId, target.BusinessId,
                dependencies.Ids.NewId);
            await OfferWrites.InsertAsync(write, ids, copy, NoConfirmations, OfferStatuses.Draft, ct);
            await OfferTextCheck.CheckAsync(write, ids.OfferId, ct);
            offerIds.Add(ids.OfferId);
        }
        var written = (await OfferRows.WrittenAsync(write, target.BranchId, offerIds, ct))
            .ToDictionary(row => row.Id);
        return offerIds.Select(id => written[id]).ToList();
    }

    private static List<FieldError> StateErrors(IReadOnlyList<OfferRow> sources) =>
        sources.Select((source, index) => source.Status switch
            {
                OfferStatuses.Suspended => new FieldError(FieldOf(index), FieldCodes.SourceSuspended,
                    "A suspended offer can't be copied."),
                OfferStatuses.Removed => new FieldError(FieldOf(index), FieldCodes.SourceRemoved,
                    "A removed offer can't be copied."),
                _ => null
            })
            .OfType<FieldError>()
            .ToList();

    /// <summary>
    /// A create's refusal, named for the offer it is about: its fields under it, or the offer itself.
    /// </summary>
    internal static IEnumerable<FieldError> Named(string field, Error error) =>
        error.Errors is { } fields
            ? fields.Select(failed => failed with { Field = $"{field}.{failed.Field}" })
            : [new FieldError(field, error.Code, error.Message)];

    private static string FieldOf(int index) => $"offerIds[{index}]";

    private static DateTimeOffset? ValidUntilAhead(DateTime? validUntil, DateTimeOffset now)
    {
        if (validUntil is not { } until) return null;
        var instant = new DateTimeOffset(DateTime.SpecifyKind(until, DateTimeKind.Utc), TimeSpan.Zero);
        return instant > now ? instant : null;
    }
}
