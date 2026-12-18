using System.Net;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 2: API-50.6, confirm the price, the stock or a service's details (design §7; CAT-06; API-03
/// idempotency; S-1, S-14).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OfferConfirmTests(PostgresFixture database) : OfferApiTestBase(database)
{
    [Fact]
    public async Task Confirming_the_price_sets_its_time_alone_and_records_a_reconfirmation()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var offerId = offer.GetProperty("id").GetGuid();
        await ExecuteAsync("""
            UPDATE catalog.offers SET price_confirmed_at = now() - interval '40 days',
              stock_confirmed_at = now() - interval '7 days' WHERE id = @offerId
            """, new { offerId });
        var version = await ScalarAsync<int>("SELECT version FROM catalog.offers WHERE id = @offerId",
            new { offerId });

        var response = await ConfirmAsync(host, branch.Owner.Token, offerId, new { fields = new[] { "PRICE" } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var confirmed = await ProviderApiTestHost.JsonAsync(response);
        Assert.Equal(("FRESH", "STALE"), (confirmed.GetProperty("price").GetProperty("freshness").GetString(),
            confirmed.GetProperty("stock").GetProperty("freshness").GetString()));
        Assert.Equal(version + 1, confirmed.GetProperty("version").GetInt32());
        Assert.Equal($"\"{version + 1}\"", response.Headers.ETag!.Tag);
        Assert.Equal(["SET", "RECONFIRMED"], await HistoryAsync(offerId));
        // A draft sends nothing (§13.1).
        Assert.Empty(await OfferEventsAsync(offerId));
    }

    [Fact]
    public async Task Confirming_stock_may_carry_a_new_status_and_quantity()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var body = await FanAsync(branch.BranchId);
        body["stockQuantity"] = 4;
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, body);
        var offerId = offer.GetProperty("id").GetGuid();

        var low = await ConfirmAsync(host, branch.Owner.Token, offerId,
            new { fields = new[] { "STOCK" }, stockStatus = "LOW_STOCK", stockQuantity = 1 });
        var kept = await ConfirmAsync(host, branch.Owner.Token, offerId, new { fields = new[] { "STOCK", "STOCK" } });
        var cleared = await ConfirmAsync(host, branch.Owner.Token, offerId,
            new { fields = new[] { "STOCK" }, stockStatus = (string?)null, stockQuantity = (int?)null });

        Assert.All(new[] { low, kept, cleared }, answer => Assert.Equal(HttpStatusCode.OK, answer.StatusCode));
        var stock = (await ProviderApiTestHost.JsonAsync(cleared)).GetProperty("stock");
        Assert.Equal("LOW_STOCK", stock.GetProperty("status").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, stock.GetProperty("quantity").ValueKind);
        Assert.Equal(["IN_STOCK 4", "LOW_STOCK 1", "LOW_STOCK 1", "LOW_STOCK -"], await StockHistoryAsync(offerId));
        Assert.Equal(["SET"], await HistoryAsync(offerId));
    }

    [Fact]
    public async Task A_service_s_details_are_confirmed_and_a_fact_that_does_not_apply_is_refused()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var dance = await CreatedOfferAsync(host, branch.Owner.Token, await DanceClassAsync(branch.BranchId));
        var fan = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var danceId = dance.GetProperty("id").GetGuid();

        var details = await ConfirmAsync(host, branch.Owner.Token, danceId,
            new { fields = new[] { "SERVICE_DETAILS", "PRICE" } });
        var stockOfService = await ConfirmAsync(host, branch.Owner.Token, danceId,
            new { fields = new[] { "STOCK" }, stockStatus = "IN_STOCK" });
        var detailsOfProduct = await ConfirmAsync(host, branch.Owner.Token, fan.GetProperty("id").GetGuid(),
            new { fields = new[] { "SERVICE_DETAILS" } });
        var badBody = await ConfirmAsync(host, branch.Owner.Token, danceId,
            new { fields = new[] { "PRICE", "COLOUR" }, stockStatus = "IN_STOCK" });

        Assert.Equal(HttpStatusCode.OK, details.StatusCode);
        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT count(*)::int FROM catalog.offer_service_confirmations WHERE offer_id = @danceId",
            new { danceId }));
        Assert.Equal(new Dictionary<string, string> { ["fields"] = "stock_not_applicable_to_service" },
            await FieldErrorsAsync(stockOfService));
        Assert.Equal(new Dictionary<string, string> { ["fields"] = "kind_not_allowed" },
            await FieldErrorsAsync(detailsOfProduct));
        Assert.Equal(new Dictionary<string, string> { ["fields"] = "invalid", ["stockStatus"] = "invalid" },
            await FieldErrorsAsync(badBody));
    }

    [Fact]
    public async Task A_confirm_needs_a_key_answers_a_replay_once_and_checks_an_if_match_it_is_sent()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var offerId = offer.GetProperty("id").GetGuid();
        var price = new { fields = new[] { "PRICE" } };
        var key = Guid.NewGuid().ToString();

        var withoutKey = await host.SendAsync(HttpMethod.Post, $"{Offers}/{offerId}/confirm", branch.Owner.Token,
            price);
        var stale = await ConfirmAsync(host, branch.Owner.Token, offerId, price, ifMatch: "\"99\"");
        var unreadable = await ConfirmAsync(host, branch.Owner.Token, offerId, price, ifMatch: "\"one\"");
        var first = await ConfirmAsync(host, branch.Owner.Token, offerId, price, key, "\"1\"");
        var replay = await ConfirmAsync(host, branch.Owner.Token, offerId, price, key, "\"1\"");

        var notJson = await host.Auth.Client.SendAsync(new HttpRequestMessage(HttpMethod.Post,
            $"{Offers}/{offerId}/confirm")
        {
            Content = new StringContent("{not json", System.Text.Encoding.UTF8, "application/json"),
            Headers =
            {
                { "Authorization", $"Bearer {branch.Owner.Token}" }, { "Idempotency-Key", Guid.NewGuid().ToString() }
            }
        });

        await AssertProblemAsync(withoutKey, HttpStatusCode.BadRequest, "validation_failed");
        await AssertProblemAsync(notJson, HttpStatusCode.BadRequest, "validation_failed");
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "version_conflict");
        await AssertProblemAsync(unreadable, HttpStatusCode.PreconditionFailed, "version_conflict");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        // The stored answer, as jsonb prints it: the same offer at the same version, not a second confirmation.
        var (firstOffer, replayed) = (await ProviderApiTestHost.JsonAsync(first),
            await ProviderApiTestHost.JsonAsync(replay));
        Assert.Equal((firstOffer.GetProperty("id").GetGuid(), firstOffer.GetProperty("version").GetInt32()),
            (replayed.GetProperty("id").GetGuid(), replayed.GetProperty("version").GetInt32()));
        Assert.True(replay.Headers.Contains("Idempotent-Replayed"));
        Assert.Equal(["SET", "RECONFIRMED"], await HistoryAsync(offerId));
    }

    [Fact]
    public async Task A_stranger_gets_404_before_the_key_or_the_body_and_a_suspended_offer_is_refused()
    {
        // S-1: the offer is checked first. S-4: a suspended offer is moderation's.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var stranger = await ManagedBranchAsync(host);
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));
        var offerId = offer.GetProperty("id").GetGuid();
        var path = $"{Offers}/{offerId}/confirm";

        var noKey = await host.SendAsync(HttpMethod.Post, path, stranger.Owner.Token, new { fields = 3 });
        var tooLarge = await ConfirmAsync(host, stranger.Owner.Token, offerId, new { note = new string('a', 70_000) });
        await ExecuteAsync("UPDATE catalog.offers SET status = 'SUSPENDED', suspended_at = now() WHERE id = @offerId",
            new { offerId });
        var suspended = await ConfirmAsync(host, branch.Owner.Token, offerId, new { fields = new[] { "PRICE" } });

        await AssertProblemAsync(noKey, HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(tooLarge, HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(suspended, HttpStatusCode.UnprocessableEntity, "invalid_state_transition");
        Assert.Equal(["SET"], await HistoryAsync(offerId));
    }

    [Fact]
    public async Task A_published_offer_s_confirmation_names_its_facts_in_OfferingChanged()
    {
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var body = await FanAsync(branch.BranchId);
        body["publish"] = true;
        var offer = await CreatedOfferAsync(host, branch.Owner.Token, body);
        var offerId = offer.GetProperty("id").GetGuid();

        var response = await ConfirmAsync(host, branch.Owner.Token, offerId,
            new { fields = new[] { "STOCK", "PRICE" }, stockStatus = "OUT_OF_STOCK" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal([("PUBLISHED", "status", 1), ("PUBLISHED", "price,stock", 2)], await OfferEventsAsync(offerId));
    }

    [Fact]
    public async Task An_orphaned_listing_s_staff_can_t_confirm_and_nothing_is_written()
    {
        // S-14, API-50.6: a confirmation by a role holder needs a VERIFIED, MANAGED business.
        await using var host = Host();
        var branch = await ManagedBranchAsync(host);
        var editor = await host.SignInAsUserAsync();
        await GrantAsync(editor.UserId, "CATALOG_EDITOR", branch.BusinessIdText, branch.BranchId);
        var offer = await CreatedOfferAsync(host, editor.Token, await FanAsync(branch.BranchId));
        var offerId = offer.GetProperty("id").GetGuid();
        var allowed = await ConfirmAsync(host, editor.Token, offerId, new { fields = new[] { "PRICE" } });
        await ExecuteAsync("UPDATE provider.businesses SET management_status = 'UNMANAGED' WHERE id = @id",
            new { id = branch.BusinessId });

        var refused = await ConfirmAsync(host, editor.Token, offerId, new { fields = new[] { "PRICE" } });

        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        await AssertProblemAsync(refused, HttpStatusCode.UnprocessableEntity, "business_unmanaged");
        Assert.Equal(["SET", "RECONFIRMED"], await HistoryAsync(offerId));
    }

    private async Task<List<string>> HistoryAsync(Guid offerId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await Dapper.SqlMapper.QueryAsync<string>(connection, """
            SELECT change_kind FROM catalog.offer_price_history WHERE offer_id = @offerId ORDER BY id
            """, new { offerId })).ToList();
    }

    private async Task<List<string>> StockHistoryAsync(Guid offerId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await Dapper.SqlMapper.QueryAsync<string>(connection, """
            SELECT stock_status || ' ' || coalesce(stock_quantity::text, '-')
            FROM catalog.offer_stock_confirmations WHERE offer_id = @offerId ORDER BY id
            """, new { offerId })).ToList();
    }
}
