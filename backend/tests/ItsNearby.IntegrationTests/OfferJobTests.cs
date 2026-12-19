using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Catalog;
using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 2: the worker's offer jobs (design §8, §23.4.1; A-8, A-11; security review S-4, S-5, S-7, S-15;
/// security code review C-5). The expiry takes PUBLISHED offers past their <c>valid_until</c>, never waiting on a
/// locked one; the purge removes archived branches' offers, deletes removed offers past the retention with their
/// histories, unreferenced provider items, old confirmations, and forgets old price-history actors. The database is
/// shared by the collection, so each test reads only its own rows.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OfferJobTests(PostgresFixture database) : OfferApiTestBase(database)
{
    private static readonly UuidV7Generator Ids = new();

    [Fact]
    public async Task Expiry_moves_published_offers_past_their_end_and_queues_the_next_batch_when_full()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var oldest = await PublishedFanAsync(host, branch, "Havells");
        var next = await PublishedFanAsync(host, branch, "Usha");
        var current = await PublishedFanAsync(host, branch, "Orient");
        // Years before any other test's offer, so a batch of one takes these first (ORDER BY valid_until, id).
        await ExecuteAsync("""
            UPDATE catalog.offers SET valid_until = '2001-01-01Z' WHERE id = @oldest;
            UPDATE catalog.offers SET valid_until = '2002-01-01Z' WHERE id = @next;
            UPDATE catalog.offers SET valid_until = now() + interval '1 day' WHERE id = @current;
            """, new { oldest, next, current });

        var clock = new TestClock();
        await RunAsync(ExpiryJob(clock, ("Catalog:Expiry:BatchSize", "1")), new { });

        Assert.Equal(("EXPIRED", "PUBLISHED", "PUBLISHED"), (await StatusAsync(oldest), await StatusAsync(next),
            await StatusAsync(current)));
        // Dated by the job's clock (A-11), to the microsecond Postgres keeps.
        Assert.Equal(clock.UtcNow.UtcTicks / 10, (await ScalarAsync<DateTime>(
            "SELECT expired_at FROM catalog.offers WHERE id = @oldest", new { oldest })).Ticks / 10);
        Assert.Equal([("EXPIRED", "status", 3)], (await OfferEventsAsync(oldest)).Skip(1));
        Assert.True(await TakeQueuedAsync(OfferExpiryJob.JobTypeName) is not null);
        await RunAsync(ExpiryJob(clock), new { });
        Assert.Equal(("EXPIRED", "PUBLISHED"), (await StatusAsync(next), await StatusAsync(current)));
        Assert.Null(await TakeQueuedAsync(OfferExpiryJob.JobTypeName));
    }

    [Fact]
    public async Task Expiry_skips_an_offer_an_edit_holds_without_waiting_and_takes_it_on_a_later_run()
    {
        // A-8, §14: SKIP LOCKED, so the job is never part of a lock cycle; a confirm holds the offer as here.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var offer = await PublishedFanAsync(host, branch, "Havells");
        await ExecuteAsync("UPDATE catalog.offers SET valid_until = now() - interval '1 minute' WHERE id = @offer",
            new { offer });
        await using var editor = await Database.DataSource.OpenConnectionAsync();
        await using var editing = await editor.BeginTransactionAsync();
        await editor.ExecuteAsync("SELECT 1 FROM catalog.offers WHERE id = @offer FOR NO KEY UPDATE", new { offer },
            editing);

        var held = RunAsync(ExpiryJob(new TestClock()), new { });
        var finished = await Task.WhenAny(held, Task.Delay(TimeSpan.FromSeconds(10))) == held;
        await editing.RollbackAsync();
        await held;
        var whileHeld = await StatusAsync(offer);
        await RunAsync(ExpiryJob(new TestClock()), new { });

        Assert.True(finished, "The expiry job waited for a locked offer.");
        Assert.Equal(("PUBLISHED", "EXPIRED"), (whileHeld, await StatusAsync(offer)));
    }

    [Fact]
    public async Task Expiry_skips_a_source_a_copy_holds_and_the_copy_keeps_what_it_read()
    {
        // ST-060 §23.12 item 3: a copy holds its sources FOR SHARE; here it is held further on, at their items. The
        // job skips the source without waiting; the copy, as read, drops the past validUntil; a later run expires it.
        await using var host = Host();
        var (branch, sibling) = await ManagedPairAsync(host);
        var offer = await PublishedFanAsync(host, branch, "Havells");
        await ExecuteAsync("UPDATE catalog.offers SET valid_until = now() - interval '1 minute' WHERE id = @offer",
            new { offer });
        await using var itemHolder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await itemHolder.BeginTransactionAsync();
        await itemHolder.ExecuteAsync("""
            SELECT 1 FROM catalog.catalog_items
            WHERE id = (SELECT catalog_item_id FROM catalog.offers WHERE id = @offer) FOR UPDATE
            """, new { offer }, holding);

        var copy = CopyOffersAsync(host, branch.Owner.Token, CopyBody(branch.BranchId, sibling, offer));
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, itemHolder.ProcessID));
        var held = RunAsync(ExpiryJob(new TestClock()), new { });
        var finished = await Task.WhenAny(held, Task.Delay(TimeSpan.FromSeconds(10))) == held;
        await holding.RollbackAsync();
        await held;
        var whileHeld = await StatusAsync(offer);
        var copied = Assert.Single((await CreatedAsync(await copy)).GetProperty("items").EnumerateArray());
        await RunAsync(ExpiryJob(new TestClock()), new { });

        Assert.True(finished, "The expiry job waited for a source a copy holds.");
        Assert.Equal(("PUBLISHED", "EXPIRED"), (whileHeld, await StatusAsync(offer)));
        Assert.Equal(JsonValueKind.Null, copied.GetProperty("validUntil").ValueKind);
    }

    [Fact]
    public async Task The_purge_deletes_what_its_retentions_allow_and_keeps_the_rest()
    {
        // Q10, S-4, S-7, S-15: a removed offer past 180 days goes with its histories; 179 days, or ever suspended,
        // stays. Batches of one, so every step's continuation runs.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var gone = await RemovedFanAsync(host, branch, "Havells", daysAgo: 181);
        var young = await RemovedFanAsync(host, branch, "Usha", daysAgo: 179);
        var suspendedOnce = await RemovedFanAsync(host, branch, "Orient", daysAgo: 200);
        await ExecuteAsync("UPDATE catalog.offers SET suspended_at = now() - interval '300 days' WHERE id = @id",
            new { id = suspendedOnce });
        var goneItem = await ItemOfAsync(gone);

        await RunPurgeAsync(("Catalog:Purge:BatchSize", "1"));

        Assert.Equal(0, await ScalarAsync<int>("""
            SELECT (SELECT count(*) FROM catalog.offers WHERE id = @gone)
                 + (SELECT count(*) FROM catalog.offer_price_history WHERE offer_id = @gone)
                 + (SELECT count(*) FROM catalog.offer_stock_confirmations WHERE offer_id = @gone)
                 + (SELECT count(*) FROM catalog.catalog_items WHERE id = @goneItem)
                 + (SELECT count(*) FROM search.search_documents WHERE id = @gone)
                 + (SELECT count(*) FROM search.search_index_state WHERE aggregate_id = @gone)
            """, new { gone, goneItem }));
        Assert.Equal(("REMOVED", "REMOVED"), (await StatusAsync(young), await StatusAsync(suspendedOnce)));
        Assert.Null(await TakeQueuedAsync(OfferPurgeJob.JobTypeName));
    }

    [Fact]
    public async Task An_archived_branch_s_offers_are_removed_on_the_archive_s_clock_and_purged_with_the_rest()
    {
        // S-7: dated by the archive; a SUSPENDED offer stays as it is (S-4). The first archived branch holds only a
        // suspended offer, so a batch of one must move past it to reach the second (lesson "a batched sweep moves
        // past rows it chose to keep").
        await using var host = Host();
        var kept = await ManagedBranchAsync(host);
        var suspended = await PublishedFanAsync(host, kept, "Havells");
        var archived = await ManagedBranchAsync(host);
        var live = await PublishedFanAsync(host, archived, "Usha");
        var recent = await ManagedBranchAsync(host);
        var recentOffer = await PublishedFanAsync(host, recent, "Orient");
        await ExecuteAsync("""
            UPDATE catalog.offers SET status = 'SUSPENDED', suspended_at = now() WHERE id = @suspended;
            UPDATE provider.branches SET status = 'ARCHIVED', archived_at = now() - interval '200 days'
            WHERE id = ANY(@oldArchives);
            UPDATE provider.businesses SET publication_status = 'ARCHIVED', archived_at = now() - interval '10 days'
            WHERE id = @recent;
            """, new
        {
            suspended, oldArchives = new[] { kept.BranchId, archived.BranchId }, recent = recent.BusinessId
        });

        await RunPurgeAsync(("Catalog:Purge:BatchSize", "1"));

        Assert.Equal(0, await ScalarAsync<int>("SELECT count(*)::int FROM catalog.offers WHERE id = @live",
            new { live }));
        Assert.Equal(("SUSPENDED", "PUBLISHED"), (await StatusAsync(suspended), await StatusAsync(recentOffer)));
    }

    [Fact]
    public async Task Old_confirmations_go_and_old_price_rows_forget_who_made_them()
    {
        // Q20, S-7: confirmations past 365 days are deleted; the price history stays, its actor nulled.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var offerId = offer.GetProperty("id").GetGuid();
        await ExecuteAsync("""
            INSERT INTO catalog.offer_stock_confirmations (id, offer_id, branch_id, stock_status, actor_user_id,
              source, confirmed_at)
            VALUES (@old, @offerId, @branchId, 'IN_STOCK', @actor, 'MANUAL', now() - interval '366 days');
            INSERT INTO catalog.offer_service_confirmations (id, offer_id, branch_id, actor_user_id, source,
              confirmed_at)
            VALUES (@oldService, @offerId, @branchId, @actor, 'MANUAL', now() - interval '366 days');
            INSERT INTO catalog.offer_stock_confirmations (id, offer_id, branch_id, stock_status, actor_user_id,
              source, confirmed_at)
            VALUES (@older, @offerId, @branchId, 'IN_STOCK', @actor, 'MANUAL', now() - interval '400 days');
            INSERT INTO catalog.offer_price_history (id, offer_id, price_type, price_amount, change_kind,
              actor_user_id, source, occurred_at)
            VALUES (@olderPrice, @offerId, 'FIXED', 1899, 'SET', @actor, 'MANUAL', now() - interval '400 days'),
                   (@oldPrice, @offerId, 'FIXED', 1999, 'CHANGED', @actor, 'MANUAL', now() - interval '366 days');
            """, new
        {
            old = Ids.NewId(), older = Ids.NewId(), oldService = Ids.NewId(), oldPrice = Ids.NewId(),
            olderPrice = Ids.NewId(), offerId,
            branchId = branch.BranchId, actor = branch.Owner.UserId
        });

        // Batches of one, so each step repeats while it still finds rows.
        await RunPurgeAsync(("Catalog:Purge:BatchSize", "1"));

        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT count(*)::int FROM catalog.offer_stock_confirmations WHERE offer_id = @offerId", new { offerId }));
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT count(*)::int FROM catalog.offer_service_confirmations WHERE offer_id = @offerId",
            new { offerId }));
        Assert.Equal(["- 1899.00", "- 1999.00", $"{branch.Owner.UserId} 2499.00"], await PriceActorsAsync(offerId));
    }

    [Fact]
    public async Task Provider_items_no_offer_points_at_are_deleted()
    {
        // C-5: an identity PATCH leaves the old item behind; the purge sweeps it, so it stops counting toward
        // Catalog:MaxItemsPerBusiness. An item an offer still points at stays.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var oldItem = await ItemOfAsync(offer.GetProperty("id").GetGuid());
        await PatchedOfferAsync(host, branch.Owner.Token, offer, new { newItem = new { model = "Festiva 1400" } });
        var newItem = await ItemOfAsync(offer.GetProperty("id").GetGuid());

        await RunPurgeAsync();

        Assert.Equal(0, await ScalarAsync<int>("SELECT count(*)::int FROM catalog.catalog_items WHERE id = @oldItem",
            new { oldItem }));
        Assert.Equal(1, await ScalarAsync<int>("SELECT count(*)::int FROM catalog.catalog_items WHERE id = @newItem",
            new { newItem }));
    }

    [Fact]
    public async Task A_purge_step_it_does_not_know_fails_the_job()
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RunAsync(PurgeJob(), new PurgeStep("SOMETHING_ELSE", null)));

        Assert.Contains("names no purge step", error.Message);
    }

    private async Task<Guid> PublishedFanAsync(ProviderApiTestHost host, OfferBranch branch, string brand)
    {
        var body = await FanAsync(branch.BranchId, name: $"{brand} fan", brand: brand, model: "Breeze");
        body["publish"] = true;
        return (await CreatedOfferAsync(host, branch.Owner.Token, body)).GetProperty("id").GetGuid();
    }

    private async Task<Guid> RemovedFanAsync(ProviderApiTestHost host, OfferBranch branch, string brand, int daysAgo)
    {
        var offerId = (await CreatedOfferAsync(host, branch.Owner.Token,
            await FanAsync(branch.BranchId, name: $"{brand} fan", brand: brand, model: "Breeze"))).GetProperty("id")
            .GetGuid();
        await ExecuteAsync("""
            UPDATE catalog.offers SET status = 'REMOVED', removed_at = now() - make_interval(days => @daysAgo)
            WHERE id = @offerId
            """, new { offerId, daysAgo });
        return offerId;
    }

    private Task<string> StatusAsync(Guid offerId) =>
        ScalarAsync<string>("SELECT status FROM catalog.offers WHERE id = @offerId", new { offerId });

    private Task<Guid> ItemOfAsync(Guid offerId) =>
        ScalarAsync<Guid>("SELECT catalog_item_id FROM catalog.offers WHERE id = @offerId", new { offerId });

    private async Task<List<string>> PriceActorsAsync(Guid offerId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<string>("""
            SELECT coalesce(actor_user_id::text, '-') || ' ' || price_amount::text
            FROM catalog.offer_price_history WHERE offer_id = @offerId ORDER BY occurred_at
            """, new { offerId })).ToList();
    }

    private static CatalogJobOptions Options(params (string Key, string Value)[] settings) =>
        CatalogJobOptions.From(new ConfigurationBuilder().AddInMemoryCollection(settings.Select(setting =>
            new KeyValuePair<string, string?>(setting.Key, setting.Value))).Build());

    private static OfferExpiryJob ExpiryJob(IClock clock, params (string Key, string Value)[] settings) =>
        new(Options(settings), new OfferEventWriter(new OutboxWriter(Ids)), new JobScheduler(Ids, clock), clock);

    private static OfferPurgeJob PurgeJob(params (string Key, string Value)[] settings) =>
        new(Options(settings), new ArchivedBranchSource(), new JobScheduler(Ids, new SystemClock()),
            new SystemClock());

    /// <summary>
    /// The daily purge, then each batch it queued, in turn, as the worker would run them, until none is left.
    /// </summary>
    private async Task RunPurgeAsync(params (string Key, string Value)[] settings)
    {
        var job = PurgeJob(settings);
        await RunAsync(job, new { windowStart = DateTimeOffset.UtcNow });
        while (await TakeQueuedAsync(OfferPurgeJob.JobTypeName) is { } payload)
            await RunAsync(job, JsonSerializer.Deserialize<PurgeStep>(payload, Jobs.PayloadJson)!);
    }

    private async Task RunAsync(IJobHandler job, object payload)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await job.HandleAsync(new JobExecution(Guid.CreateVersion7(), job.JobType,
            JsonSerializer.Serialize(payload, Jobs.PayloadJson), 1, null, connection, transaction),
            CancellationToken.None);
        await transaction.CommitAsync();
    }

    /// <summary>A queued job of the type, deleted as the worker would lease it; its payload, or null.</summary>
    private async Task<string?> TakeQueuedAsync(string type)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<string?>("""
            DELETE FROM platform.jobs
            WHERE id = (SELECT id FROM platform.jobs WHERE type = @type AND status = 'QUEUED' ORDER BY id LIMIT 1)
            RETURNING payload::text
            """, new { type });
    }
}
