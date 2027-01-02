using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Catalog;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-100 slice 1 (design §5, §6): an item's texts are read for barred words as it is saved, in the save's
/// transaction, and by the job when no save did. What customers see doesn't change yet.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OfferTextHoldTests(PostgresFixture database) : OfferCopyTestBase(database)
{
    private static readonly UuidV7Generator Ids = new();

    [Fact]
    public async Task An_ordinary_item_is_checked_as_it_is_saved_and_not_held()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);

        var offer = IdOf(await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId)));

        Assert.Equal((ScreenedText.Version, ""), await CheckOfAsync(offer));
        Assert.Empty(await HoldsAsync(offer));
    }

    [Theory]
    [InlineData("name", "Old Monk rum", "rum")]
    [InlineData("brand", "Kingfisher beer", "beer")]
    public async Task A_word_in_the_catalog_items_own_texts_holds_the_item(string field, string text, string word)
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var body = await FanAsync(branch.BranchId);
        ((Dictionary<string, object?>)body["newItem"]!)[field] = text;

        var offer = IdOf(await CreatedOfferAsync(host, branch.Owner.Token, body));

        Assert.Equal((ScreenedText.Version, "ITEM"), await CheckOfAsync(offer));
        Assert.Equal([new HoldRow("WAITING", word, false)], await HoldsAsync(offer));
    }

    [Fact]
    public async Task A_change_of_the_text_ends_the_hold_and_keeps_its_record_without_the_words()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var body = await FanAsync(branch.BranchId);
        body["description"] = "Comes with whisky";
        var created = await CreatedOfferAsync(host, branch.Owner.Token, body);

        await PatchedOfferAsync(host, branch.Owner.Token, created, new { description = "Comes with a remote" });

        Assert.Equal((ScreenedText.Version, ""), await CheckOfAsync(IdOf(created)));
        Assert.Equal([new HoldRow("ENDED", "", false)], await HoldsAsync(IdOf(created)));
    }

    [Fact]
    public async Task The_check_moves_neither_the_version_nor_the_date_of_the_last_change()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var created = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var offer = IdOf(created);
        Assert.Equal(1, created.GetProperty("version").GetInt32());
        // As a row that an older release wrote, and as after a change of the list.
        await ExecuteAsync("UPDATE catalog.offers SET words_list_version = 0 WHERE id = @offer", new { offer });
        var before = await StampAsync(offer);

        await RunJobAsync();

        Assert.Equal(before, await StampAsync(offer));
        Assert.Equal((ScreenedText.Version, ""), await CheckOfAsync(offer));
    }

    [Fact]
    public async Task A_text_written_past_the_check_counts_as_unchecked_until_the_job_reads_it()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var offer = IdOf(await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId)));

        await ExecuteAsync("UPDATE catalog.offers SET description = 'Cold beer' WHERE id = @offer", new { offer });
        Assert.Equal(0, (await CheckOfAsync(offer)).ListVersion);
        await RunJobAsync();

        Assert.Equal((ScreenedText.Version, "ITEM"), await CheckOfAsync(offer));
        Assert.Equal([new HoldRow("WAITING", "beer", false)], await HoldsAsync(offer));
    }

    [Fact]
    public async Task A_price_change_leaves_the_check_as_it_was()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var created = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var checkedAt = await CheckedAtAsync(IdOf(created));

        await PatchedOfferAsync(host, branch.Owner.Token, created, new { priceAmount = 1999 });

        Assert.Equal(checkedAt, await CheckedAtAsync(IdOf(created)));
    }

    [Fact]
    public async Task After_a_refusal_a_harmless_looking_text_waits_too()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var body = await FanAsync(branch.BranchId);
        body["description"] = "Comes with whisky";
        var created = await CreatedOfferAsync(host, branch.Owner.Token, body);
        await DecideAsync(IdOf(created), "REFUSED");

        await PatchedOfferAsync(host, branch.Owner.Token, created, new { description = "Comes with the usual" });

        Assert.Equal((ScreenedText.Version, "ITEM"), await CheckOfAsync(IdOf(created)));
        Assert.Equal([new HoldRow("ENDED", "", true), new HoldRow("WAITING", "", true)],
            await HoldsAsync(IdOf(created)));
    }

    [Theory]
    [InlineData("CLEARED", "")]
    [InlineData("WAITING", "ITEM")]
    public async Task A_copy_in_another_branch_shares_what_staff_decided(string state, string hidden)
    {
        await using var host = Host();
        var (branch, sibling) = await ManagedPairAsync(host);
        var body = await FanAsync(branch.BranchId);
        body["description"] = "Comes with whisky";
        var source = IdOf(await CreatedOfferAsync(host, branch.Owner.Token, body));
        if (state == "CLEARED") await DecideAsync(source, state);

        var copy = IdOf(await SingleCopyAsync(await CopyOffersAsync(host, branch.Owner.Token,
            CopyBody(branch.BranchId, sibling, source))));

        Assert.Equal((ScreenedText.Version, hidden), await CheckOfAsync(copy));
        Assert.Equal([new HoldRow(state, "whisky", false)], await HoldsAsync(copy));
    }

    [Fact]
    public async Task The_job_passes_over_an_item_that_a_save_holds_and_reads_its_new_text_later()
    {
        // CS-48: read before the save commits, the old text would be stored as the new one's answer.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var offer = IdOf(await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId)));
        await ExecuteAsync("UPDATE catalog.offers SET words_list_version = 0 WHERE id = @offer", new { offer });
        await using var editor = await Database.DataSource.OpenConnectionAsync();
        await using var editing = await editor.BeginTransactionAsync();
        await editor.ExecuteAsync("UPDATE catalog.offers SET description = 'Cold beer' WHERE id = @offer",
            new { offer }, editing);

        var run = RunJobAsync();
        var finished = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(30))) == run;
        await editing.CommitAsync();
        await run;
        var whileHeld = (await CheckOfAsync(offer)).ListVersion;
        await RunJobAsync();

        Assert.True(finished, "The job waited for a locked item.");
        Assert.Equal(0, whileHeld);
        Assert.Equal((ScreenedText.Version, "ITEM"), await CheckOfAsync(offer));
    }

    [Fact]
    public async Task A_save_waits_for_the_job_and_its_text_is_read_after()
    {
        // The other order: the job has read the old text and not committed yet.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var created = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var offer = IdOf(created);
        await ExecuteAsync("UPDATE catalog.offers SET words_list_version = 0 WHERE id = @offer", new { offer });
        created = await OfferAsync(host, branch.Owner.Token, offer);
        await using var worker = await Database.DataSource.OpenConnectionAsync();
        await using var working = await worker.BeginTransactionAsync();
        await TextHolds.CheckAsync(worker, working, OfferTextCheck.Offers, [offer], CancellationToken.None);

        var save = PatchedOfferAsync(host, branch.Owner.Token, created, new { description = "Cold beer" });
        var waited = await Task.WhenAny(save, Task.Delay(TimeSpan.FromSeconds(1))) != save;
        await working.CommitAsync();
        await save;

        Assert.True(waited, "The save didn't wait for the job's lock.");
        Assert.Equal((ScreenedText.Version, "ITEM"), await CheckOfAsync(offer));
    }

    [Fact]
    public async Task A_full_batch_queues_the_next()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var offer = IdOf(await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId)));
        await ExecuteAsync("UPDATE catalog.offers SET words_list_version = 0 WHERE id = @offer", new { offer });

        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await RunJobAsync(connection, transaction, batchSize: 1);

        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT count(*)::int FROM platform.jobs WHERE type = @type AND status = 'QUEUED'",
            new { type = OfferTextCheck.JobType }, transaction));
        await transaction.RollbackAsync();
    }

    private async Task RunJobAsync()
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        // One batch for every row that the other tests left.
        await RunJobAsync(connection, transaction, batchSize: 100_000);
        await transaction.CommitAsync();
    }

    private static Task RunJobAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, int batchSize) =>
        new WordCheckJob(OfferTextCheck.JobType, [OfferTextCheck.Offers], new JobScheduler(Ids, new SystemClock()),
            batchSize).HandleAsync(new JobExecution(Ids.NewId(), OfferTextCheck.JobType, "{}", 1, null, connection,
            transaction), CancellationToken.None);

    /// <summary>What a staff member decided, as slice 2's page will store it.</summary>
    private Task DecideAsync(Guid offer, string state) => ExecuteAsync("""
        UPDATE catalog.offer_holds SET state = @state, decided_by = gen_random_uuid(), decided_at = now()
        WHERE subject_id = @offer AND state = 'WAITING'
        """, new { offer, state });

    private async Task<(int ListVersion, string Hidden)> CheckOfAsync(Guid offer)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<(int, string)>("""
            SELECT words_list_version, array_to_string(words_hidden, ',') FROM catalog.offers WHERE id = @offer
            """, new { offer });
    }

    private Task<DateTime> CheckedAtAsync(Guid offer) =>
        ScalarAsync<DateTime>("SELECT words_checked_at FROM catalog.offers WHERE id = @offer", new { offer });

    private async Task<(int Version, DateTime UpdatedAt)> StampAsync(Guid offer)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<(int, DateTime)>(
            "SELECT version, updated_at FROM catalog.offers WHERE id = @offer", new { offer });
    }

    private async Task<List<HoldRow>> HoldsAsync(Guid offer)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<HoldRow>("""
            SELECT state, array_to_string(words_found, ',') AS words, is_after_refusal AS isAfterRefusal
            FROM catalog.offer_holds WHERE subject_id = @offer ORDER BY created_at, id
            """, new { offer })).ToList();
    }

    private sealed record HoldRow(string State, string Words, bool IsAfterRefusal);
}
