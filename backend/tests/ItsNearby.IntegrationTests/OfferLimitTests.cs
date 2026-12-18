using System.Net;
using System.Text;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 slice 1: the limits of offer writes (ENT-01; security review S-5, S-11, code review C-6): the body's size
/// and readable text, the offers of a branch, and the items of a business.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OfferLimitTests(PostgresFixture database) : OfferApiTestBase(database)
{
    [Fact]
    public async Task A_body_over_64_KiB_or_not_json_is_refused_before_it_is_used()
    {
        // S-11: the bytes read are counted, whatever length is declared.
        await using var host = Host();
        var branch = await DraftBranchAsync(host);
        var large = await FanAsync(branch.BranchId);
        large["description"] = new string('d', 70 * 1024);
        HttpRequestMessage Raw(string json)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, Offers)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
            request.Headers.Authorization = new("Bearer", branch.Creator.Token);
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            return request;
        }

        await AssertProblemAsync(await CreateAsync(host, branch.Creator.Token, large),
            HttpStatusCode.RequestEntityTooLarge, "payload_too_large");
        await AssertProblemAsync(await host.Auth.Client.SendAsync(Raw("{\"branchId\": ")), HttpStatusCode.BadRequest,
            "validation_failed");
        await AssertProblemAsync(await host.Auth.Client.SendAsync(Raw("[1]")), HttpStatusCode.BadRequest,
            "validation_failed");
        // Security code review C-6: an escaped lone surrogate is JSON, but not text .NET can read; 400, not 500.
        await AssertProblemAsync(await host.Auth.Client.SendAsync(Raw(
            $$"""{"branchId": "{{branch.BranchId}}", "titleOverride": "\uD800"}""")), HttpStatusCode.BadRequest,
            "validation_failed");
        await AssertProblemAsync(await host.Auth.Client.SendAsync(Raw("""{"\uDC00": [1]}""")),
            HttpStatusCode.BadRequest, "validation_failed");
    }

    [Fact]
    public async Task A_branch_stops_at_its_offer_limit_and_removed_offers_don_t_count()
    {
        // ENT-01, set to 1 here.
        await using var host = Host(new Dictionary<string, string?> { ["Catalog:MaxOffersPerBranch"] = "1" });
        var branch = await DraftBranchAsync(host);
        var first = await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));
        var second = await FanAsync(branch.BranchId, name: "Crompton fan", brand: "Crompton", model: "HS 900");

        var refused = await CreateAsync(host, branch.Creator.Token, second);
        await ExecuteAsync("UPDATE catalog.offers SET status = 'REMOVED', removed_at = now() WHERE id = @id",
            new { id = first.GetProperty("id").GetGuid() });
        var afterRemoval = await CreateAsync(host, branch.Creator.Token, second);

        await AssertProblemAsync(refused, HttpStatusCode.UnprocessableEntity, "offer_limit_reached");
        await CreatedAsync(afterRemoval);
        await AssertProblemAsync(await GetAsync(host, branch.Creator.Token, first.GetProperty("id").GetGuid()),
            HttpStatusCode.NotFound, "not_found");
    }

    [Fact]
    public async Task A_business_stops_at_its_item_limit_but_may_reuse_its_items()
    {
        // S-5, set to 1 here.
        await using var host = Host(new Dictionary<string, string?> { ["Catalog:MaxItemsPerBusiness"] = "1" });
        var branch = await DraftBranchAsync(host);
        var sibling = await SiblingBranchAsync(host, branch);
        await CreatedOfferAsync(host, branch.Creator.Token, await FanAsync(branch.BranchId));

        var another = await CreateAsync(host, branch.Creator.Token,
            await FanAsync(branch.BranchId, name: "Crompton fan", brand: "Crompton", model: "HS 900"));
        var reused = await CreateAsync(host, branch.Creator.Token, await FanAsync(sibling));

        await AssertProblemAsync(another, HttpStatusCode.UnprocessableEntity, "item_limit_reached");
        await CreatedAsync(reused);
    }
}
