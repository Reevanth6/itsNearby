using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Catalog;

/// <summary>An API-50.8 call: who, which offer, and the version they read (null without If-Match).</summary>
public sealed record OfferTransition(Guid Caller, Guid OfferId, int? Version);

/// <summary>An offer locked for a write, with its branch as Provider answered and the category rules read.</summary>
public sealed record LockedOffer(OfferWrite Write, CatalogBranch Branch, OfferRow Current, CategoryRuleBook Rules)
{
    public OfferIds Ids(Func<Guid> newHistoryId) =>
        new(Current.Id, Branch.BranchId, Branch.BusinessId, newHistoryId);
}

/// <summary>
/// API-50.8 (ST-060 design §8, SM-05): publish, pause and DELETE, each at the version the caller read (If-Match, 428
/// without, 412 when stale), after the permission check (404 to anyone else first, S-1). Each takes the business
/// <c>FOR SHARE</c>, the branch and the offer <c>FOR NO KEY UPDATE</c> (§14) and writes the status, and for a
/// published offer <c>OfferingChanged</c>, in one transaction. A SUSPENDED offer is moderation's (S-4).
/// </summary>
public sealed class OfferLifecycle(IDbConnectionFactory database, OfferAccess access, OfferDependencies dependencies)
{
    private static readonly Confirmations NothingStated = new(null, false, false);

    /// <summary>
    /// DRAFT, PAUSED or EXPIRED → PUBLISHED once every check passes (§8, S-2, A-11); PUBLISHED answers as it is and
    /// writes nothing. Refused to a role holder of a business that isn't VERIFIED and MANAGED (S-14).
    /// </summary>
    public Task<Result<ProviderOfferDto>> PublishAsync(OfferTransition transition, CancellationToken ct) =>
        InTransactionAsync(transition, ManagementRule.RequiresManaged, async locked =>
        {
            if (locked.Current.Status == OfferStatuses.Suspended)
                return Result<ProviderOfferDto>.Fail(CatalogErrors.Suspended);
            if (locked.Current.Status == OfferStatuses.Published) return AnswerOf(locked, locked.Current);
            var errors = PublishChecks.ErrorsOf(FactsOf(locked));
            if (errors.Count > 0) return Result<ProviderOfferDto>.Fail(CatalogErrors.PublishBlocked(errors));
            return AnswerOf(locked, await SetStatusAsync(locked, OfferStatuses.Published, ct));
        }, ct);

    /// <summary>
    /// PUBLISHED → PAUSED; PAUSED answers as it is and writes nothing; anything else is 422 (§8). Allowed to the staff
    /// of an orphaned listing, since it only takes a claim down (S-14).
    /// </summary>
    public Task<Result<ProviderOfferDto>> PauseAsync(OfferTransition transition, CancellationToken ct) =>
        InTransactionAsync(transition, ManagementRule.AnyManagement, async locked => locked.Current.Status switch
        {
            OfferStatuses.Paused => AnswerOf(locked, locked.Current),
            OfferStatuses.Published => AnswerOf(locked, await SetStatusAsync(locked, OfferStatuses.Paused, ct)),
            OfferStatuses.Suspended => Result<ProviderOfferDto>.Fail(CatalogErrors.Suspended),
            _ => Result<ProviderOfferDto>.Fail(CatalogErrors.NotPausable)
        }, ct);

    /// <summary>
    /// Any status but SUSPENDED → REMOVED, dated and attributed (S-6), gone from the provider API (404) and freeing its
    /// item and SKU in the branch; the purge deletes it later (§23.4.1). A SUSPENDED offer stays (S-4).
    /// </summary>
    public Task<Result<bool>> RemoveAsync(OfferTransition transition, CancellationToken ct) =>
        InTransactionAsync(transition, ManagementRule.AnyManagement, async locked =>
        {
            if (locked.Current.Status == OfferStatuses.Suspended) return Result<bool>.Fail(CatalogErrors.Suspended);
            var version = await OfferWrites.SetStatusAsync(locked.Write, locked.Current.Id, OfferStatuses.Removed, ct);
            await dependencies.Recorder.RemovedAsync(locked.Write, locked.Current, version);
            return Result<bool>.Ok(true);
        }, ct);

    /// <summary>
    /// The steps every transition shares: the unlocked check (404), If-Match (428), the locks and the locked checks
    /// (404, 412, S-14's 422), then the transition, committed only when it succeeds.
    /// </summary>
    private async Task<Result<T>> InTransactionAsync<T>(OfferTransition transition, ManagementRule rule,
        Func<LockedOffer, Task<Result<T>>> act, CancellationToken ct)
    {
        var allowed = await access.BranchOfOfferAsync(transition.Caller, transition.OfferId,
            ProviderPermissions.CatalogOfferEdit, ct);
        if (allowed is null) return Result<T>.Fail(CatalogErrors.NotFound);
        if (transition.Version is not { } version) return Result<T>.Fail(CatalogErrors.PreconditionRequired);
        var book = await dependencies.Rules.GetAsync(ct);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var write = new OfferWrite(connection, transaction, transition.Caller, dependencies.Clock.UtcNow);
        var branch = await access.LockAsync(write, allowed.BranchId, ProviderPermissions.CatalogOfferEdit, rule, ct);
        if (!branch.IsSuccess) return Result<T>.Fail(branch.Error);
        var current = await OfferRows.ReadAsync(connection, transaction, transition.OfferId, allowed.BranchId, ct);
        if (current is null) return Result<T>.Fail(CatalogErrors.NotFound);
        if (current.Version != version) return Result<T>.Fail(CatalogErrors.VersionConflict);
        var result = await act(new LockedOffer(write, branch.Value, current, book));
        if (result.IsSuccess) await transaction.CommitAsync(ct);
        return result;
    }

    private async Task<OfferRow> SetStatusAsync(LockedOffer locked, string status, CancellationToken ct)
    {
        await OfferWrites.SetStatusAsync(locked.Write, locked.Current.Id, status, ct);
        return await dependencies.Recorder.FinishAsync(locked.Write, locked.Ids(dependencies.Ids.NewId),
            locked.Current, NothingStated, ct);
    }

    /// <summary>
    /// The publish checks' facts of a stored offer: its expiry counts only while it is EXPIRED (A-11).
    /// </summary>
    private static PublishFacts FactsOf(LockedOffer locked)
    {
        var offer = locked.Current;
        return new PublishFacts(offer.Item.Kind, locked.Rules.Find(offer.Item.CategoryId), offer.Price.Type!,
            offer.StockStatus, Utc(offer.ValidUntil), Utc(offer.PriceConfirmedAt),
            offer.Status == OfferStatuses.Expired ? Utc(offer.ExpiredAt) : null, locked.Branch.IsDraftCreator,
            locked.Write.Now);
    }

    private Result<ProviderOfferDto> AnswerOf(LockedOffer locked, OfferRow offer) =>
        Result<ProviderOfferDto>.Ok(OfferDtos.From(offer,
            FreshnessContext.Of(locked.Rules, dependencies.Clock.UtcNow, locked.Branch)));

    private static DateTimeOffset? Utc(DateTime? timestamp) => timestamp is { } value
        ? new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc), TimeSpan.Zero)
        : null;
}
