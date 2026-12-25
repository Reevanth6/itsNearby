using System.Buffers.Text;
using System.Net;
using System.Text;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 4: <c>GET /v1/branches/{branchId}/offers</c> (API-21.2) and <c>GET /v1/offers/{offerId}</c>
/// (API-21.3) as a guest calls them (design §12; S-8, S-9, A-21).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PublicOfferApiTests(PostgresFixture database) : PublicOfferTestBase(database)
{
    /// <summary><c>{"title":"a","id":"00000000-0000-0000-0000-000000000000"}</c>: a title with the empty id.</summary>
    private const string EmptyIdCursor =
        "eyJ0aXRsZSI6ImEiLCJpZCI6IjAwMDAwMDAwLTAwMDAtMDAwMC0wMDAwLTAwMDAwMDAwMDAwMCJ9";

    [Fact]
    public async Task A_branch_pages_its_public_offers_by_title_then_id()
    {
        // API-21.2, design §12: order by title, then id; the cursor carries both. A draft isn't public.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var usha = await PublishedFanAsync(host, branch, "Usha fan");
        var bajaj = await PublishedFanAsync(host, branch, "Bajaj fan");
        var secondUsha = await PublishedFanAsync(host, branch, "Usha fan",
            change: body => ((Dictionary<string, object?>)body["newItem"]!)["model"] = "Striker");
        await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId, name: "Orient fan"));
        var path = $"/v1/branches/{branch.BranchId}/offers";

        var first = await GuestJsonAsync(host, $"{path}?limit=2");
        var second = await GuestJsonAsync(host, $"{path}?limit=2&cursor={first.GetProperty("nextCursor")}");
        var whole = await GuestJsonAsync(host, path);

        // Postgres orders uuids as their text does.
        var (lower, higher) = string.CompareOrdinal(usha.ToString(), secondUsha.ToString()) < 0
            ? (usha, secondUsha)
            : (secondUsha, usha);
        Assert.Equal([bajaj, lower], IdsOf(first.GetProperty("items")));
        Assert.Equal([higher], IdsOf(second.GetProperty("items")));
        Assert.Equal(JsonValueKind.Null, second.GetProperty("nextCursor").ValueKind);
        Assert.Equal(["Bajaj fan", "Usha fan", "Usha fan"], TitlesOf(whole.GetProperty("items")));
    }

    [Theory]
    [InlineData("en", new[] { "Alpha fan", "Beta fan", "Gamma fan" })]
    [InlineData("kn", new[] { "Beta fan", "ಅಡುಗೆಮನೆ ಫ್ಯಾನ್", "ಸೀಲಿಂಗ್ ಫ್ಯಾನ್" })]
    public async Task A_page_is_ordered_by_the_title_shown_in_the_requests_language(string lang, string[] titles)
    {
        // A-21: the Kannada title where there is one, else the English, compared byte by byte; a cursor of one
        // card a page carries a Kannada title through to the next page.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        await PublishedFanAsync(host, branch, "Alpha fan", "ಸೀಲಿಂಗ್ ಫ್ಯಾನ್");
        await PublishedFanAsync(host, branch, "Beta fan");
        await PublishedFanAsync(host, branch, "Gamma fan", "ಅಡುಗೆಮನೆ ಫ್ಯಾನ್");

        var shown = new List<string>();
        var path = $"/v1/branches/{branch.BranchId}/offers?limit=1&lang={lang}";
        for (var page = await GuestJsonAsync(host, path); ;)
        {
            shown.AddRange(TitlesOf(page.GetProperty("items")));
            if (page.GetProperty("nextCursor").GetString() is not { } cursor) break;
            page = await GuestJsonAsync(host, $"{path}&cursor={cursor}");
        }

        Assert.Equal(titles, shown);
    }

    [Theory]
    [InlineData("limit=0", "validation_failed")]
    [InlineData("limit=51", "validation_failed")]
    [InlineData("cursor=not*base64", "invalid_cursor")]
    [InlineData("cursor=e30", "invalid_cursor")] // {}
    [InlineData("cursor=" + EmptyIdCursor, "invalid_cursor")]
    [InlineData("cursor=WzFd", "invalid_cursor")] // [1]
    public async Task A_page_refuses_a_limit_out_of_range_and_a_cursor_it_didnt_write(string query, string code)
    {
        // API-21.2: limit 1 to 50 (03 §4.1); a cursor that isn't a title and a non-empty id is refused.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);

        var response = await host.Auth.Client.GetAsync($"/v1/branches/{branch.BranchId}/offers?{query}");

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, code);
    }

    [Fact]
    public async Task A_cursor_longer_than_any_this_endpoint_writes_is_refused()
    {
        // The cap holds a position of 200 characters at 12 bytes each and 64 more (2464 bytes): JSON padded to the
        // cap is read, one byte more is refused unread.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var longest = JsonSerializer.SerializeToUtf8Bytes(new { title = new string('ಅ', 200), id = Guid.NewGuid() },
            new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var path = $"/v1/branches/{branch.BranchId}/offers?cursor=";

        var accepted = await host.Auth.Client.GetAsync(path + Padded(longest, 2464));
        var refused = await host.Auth.Client.GetAsync(path + Padded(longest, 2465));

        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "invalid_cursor");
    }

    private static string Padded(byte[] json, int length) => Base64Url.EncodeToString(
        [.. Encoding.UTF8.GetBytes(new string(' ', length - json.Length)), .. json]);

    [Theory]
    [InlineData("a NUL", HttpStatusCode.BadRequest)]
    [InlineData("a lone high surrogate", HttpStatusCode.BadRequest)]
    [InlineData("a lone low surrogate", HttpStatusCode.BadRequest)]
    [InlineData("a byte that isn't UTF-8", HttpStatusCode.BadRequest)]
    [InlineData("201 characters", HttpStatusCode.BadRequest)]
    [InlineData("200 characters outside the BMP", HttpStatusCode.OK)]
    public async Task A_cursor_is_read_only_with_a_title_this_endpoint_could_have_written(string title,
        HttpStatusCode status)
    {
        // Security code review C-17: a NUL reached Postgres, which refuses it in text (a 500, not a 400). A title
        // is well-formed text of at most 200 characters, counted by code point as left() counts them.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        byte[] titleJson = title switch
        {
            "a NUL" => Encoding.ASCII.GetBytes(@"\u0000"),
            "a lone high surrogate" => Encoding.ASCII.GetBytes(@"a\uD800"),
            "a lone low surrogate" => Encoding.ASCII.GetBytes(@"\uDC00a"),
            "a byte that isn't UTF-8" => [(byte)'a', 0xFF, (byte)'b'],
            "201 characters" => Encoding.ASCII.GetBytes(new string('a', 201)),
            _ => Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat(char.ConvertFromUtf32(0x1F600), 200)))
        };
        byte[] position =
        [
            .. Encoding.ASCII.GetBytes("{\"title\":\""), .. titleJson,
            .. Encoding.ASCII.GetBytes($"\",\"id\":\"{Guid.CreateVersion7()}\"}}")
        ];

        var response = await host.Auth.Client.GetAsync(
            $"/v1/branches/{branch.BranchId}/offers?cursor={Base64Url.EncodeToString(position)}");

        Assert.Equal(status, response.StatusCode);
        if (status == HttpStatusCode.BadRequest)
            await AssertProblemAsync(response, status, "invalid_cursor");
    }

    [Fact]
    public async Task A_branch_that_isnt_public_has_no_offer_page()
    {
        // API-21.2 answers as API-21.1 does: a draft branch, an unknown one and a malformed id are each 404.
        await using var host = Host();
        var draft = await ManagedBranchAsync(host);

        foreach (var id in new[] { draft.BranchId.ToString(), Guid.NewGuid().ToString(), "not-an-id" })
            await AssertProblemAsync(await host.Auth.Client.GetAsync($"/v1/branches/{id}/offers"),
                HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task A_products_detail_has_its_mrp_and_a_branch_block_without_a_place()
    {
        // API-21.3, owner Q17: the MRP on the detail only. S-8: the branch's public names, slug, location type and
        // locality, never a point, an address or a distance.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var fan = await PublishedFanAsync(host, branch, "Usha fan", change: body => body["mrpAmount"] = 2999);

        var detail = await GuestJsonAsync(host, $"/v1/offers/{fan}");
        var card = (await GuestJsonAsync(host, $"/v1/branches/{branch.BranchId}/offers")).GetProperty("items")[0];

        Assert.Equal(2999m, detail.GetProperty("price").GetProperty("mrp").GetDecimal());
        Assert.False(card.GetProperty("price").TryGetProperty("mrp", out _));
        Assert.Equal("IN_STOCK", detail.GetProperty("stock").GetProperty("status").GetString());
        var block = detail.GetProperty("branch");
        Assert.Equal(["id", "isVerifiedProvider", "localityName", "locationType", "name", "slug"], NamesOf(block));
        Assert.Equal((branch.BranchId, "Meera Tailoring Works – Ravi Plumbing", "SERVICE_AREA_ONLY", "Koramangala",
                true),
            (block.GetProperty("id").GetGuid(), block.GetProperty("name").GetString(),
                block.GetProperty("locationType").GetString(), block.GetProperty("localityName").GetString(),
                block.GetProperty("isVerifiedProvider").GetBoolean()));
        Assert.False(detail.TryGetProperty("serviceDetails", out _));
    }

    [Fact]
    public async Task A_classs_detail_has_its_batches_and_service_details_and_no_stock()
    {
        // API-21.3, 08 G-3: a service's batches and when its details were confirmed. Owner Q17 and V2-LIF-03.1: an
        // MRP and a stock are a product's, so a service shows neither, whatever its row holds.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var dance = await PublishedClassAsync(host, branch);
        await ExecuteAsync("UPDATE catalog.offers SET mrp_amount = 2000, stock_status = 'IN_STOCK' WHERE id = @dance",
            new { dance });

        var detail = await GuestJsonAsync(host, $"/v1/offers/{dance}?lang=kn");

        Assert.Equal("ತಿಂಗಳು", detail.GetProperty("price").GetProperty("unit").GetString());
        Assert.Equal("FRESH", detail.GetProperty("serviceDetails").GetProperty("freshness").GetString());
        Assert.Equal("BEGINNER", detail.GetProperty("batches")[0].GetProperty("level").GetString());
        Assert.False(detail.TryGetProperty("stock", out _));
        Assert.False(detail.GetProperty("price").TryGetProperty("mrp", out _));
    }

    [Fact]
    public async Task An_offer_that_isnt_public_has_no_detail()
    {
        // API-21.3: an offer not in v_public_offers (a draft), an unknown id and a malformed one are each 404.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var draft = await CreatedOfferAsync(host, branch.Owner.Token, await FanAsync(branch.BranchId));

        foreach (var id in new[] { draft.GetProperty("id").GetString()!, Guid.NewGuid().ToString(), "not-an-id" })
            await AssertProblemAsync(await host.Auth.Client.GetAsync($"/v1/offers/{id}"), HttpStatusCode.NotFound,
                "not_found");
    }

    [Fact]
    public async Task A_quote_shows_no_amount()
    {
        // 01 §5.2, AC-CAT-02: "Call for price", with nothing to compare.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var quote = await PublishedFanAsync(host, branch, "Usha fan", change: body =>
        {
            body["priceType"] = "QUOTE";
            body.Remove("priceAmount");
        });

        var price = (await GuestJsonAsync(host, $"/v1/offers/{quote}")).GetProperty("price");

        Assert.Equal(["confirmedAt", "currency", "freshness", "type"], NamesOf(price));
    }

    [Fact]
    public async Task A_confirmation_before_the_last_management_change_counts_as_none()
    {
        // S-9: after a reclaim, the previous management's word is neither shown nor fresh; a confirmation by the
        // new management is. At the same moment as the change counts as before it.
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var fan = await PublishedFanAsync(host, branch, "Usha fan");
        var changedAt = DateTimeOffset.UtcNow.AddMinutes(-30);
        await ManagementAsync(branch.BusinessId, "MANAGED", changedAt);

        await PriceConfirmedAsync(fan, changedAt);
        var before = (await GuestJsonAsync(host, $"/v1/offers/{fan}")).GetProperty("price");
        await PriceConfirmedAsync(fan, changedAt.AddMinutes(1));
        var after = (await GuestJsonAsync(host, $"/v1/offers/{fan}")).GetProperty("price");

        Assert.Equal((JsonValueKind.Null, "STALE"),
            (before.GetProperty("confirmedAt").ValueKind, before.GetProperty("freshness").GetString()));
        Assert.Equal(("FRESH", changedAt.AddMinutes(1).ToUnixTimeSeconds()),
            (after.GetProperty("freshness").GetString(),
                after.GetProperty("confirmedAt").GetDateTimeOffset().ToUnixTimeSeconds()));
    }

    [Fact]
    public async Task A_business_that_isnt_managed_shows_no_stock_and_when_its_price_was_last_confirmed()
    {
        // V2-LIF-03.1, INV-06: nobody answers for the stock of a business nobody manages. DEC-073 item 4: "Last
        // confirmed price ({date})", from before the business lost its owner (BUG-032).
        await using var host = Host();
        var branch = await PublicBranchAsync(host);
        var fan = await PublishedFanAsync(host, branch, "Usha fan");
        await ManagementAsync(branch.BusinessId, "UNMANAGED", DateTimeOffset.UtcNow.AddDays(1));

        var detail = await GuestJsonAsync(host, $"/v1/offers/{fan}");

        Assert.False(detail.TryGetProperty("stock", out _));
        Assert.Equal(("STALE", JsonValueKind.String), (detail.GetProperty("price").GetProperty("freshness").GetString(),
            detail.GetProperty("price").GetProperty("confirmedAt").ValueKind));
    }
}
