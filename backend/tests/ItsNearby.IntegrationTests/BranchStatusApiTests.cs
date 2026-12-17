using System.Net;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 4a: hiding and archiving a branch (API-40.14, SM-04; design §16.2, DEC-051): reason codes only, the
/// audit row, and an archived branch gone from the provider API with its private address deleted (S-3).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchStatusApiTests(PostgresFixture database) : BranchPublicationTestBase(database)
{
    [Fact]
    public async Task The_owner_hides_a_published_branch_and_publishes_it_again()
    {
        await using var host = Host();
        var published = await PublishedBranchAsync(host);

        var response = await ChangeAsync(host, published.Owner.Token, published.Branch, "unpublish",
            "TEMPORARILY_CLOSED");
        var hidden = await ProviderApiTestHost.JsonAsync(response);
        var republished = await PublishAsync(host, published.Owner.Token, hidden.GetProperty("branch"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var version = published.Branch.GetProperty("version").GetInt32() + 1;
        var branch = hidden.GetProperty("branch");
        Assert.Equal(("HIDDEN", version, $"\"{version}\""), (branch.GetProperty("status").GetString(),
            branch.GetProperty("version").GetInt32(), response.Headers.ETag?.Tag));
        Assert.Empty(hidden.GetProperty("warnings").EnumerateArray());
        Assert.Equal(HttpStatusCode.OK, republished.StatusCode);
        var audits = await AuditsAsync(published.BranchId);
        Assert.Equal(["BRANCH_PUBLISHED", "BRANCH_UNPUBLISHED", "BRANCH_PUBLISHED"],
            audits.Select(audit => audit.Action));
        Assert.Equal("""{"to": "HIDDEN", "from": "PUBLISHED", "reasonCode": "TEMPORARILY_CLOSED"}""", audits[1].Diff);
        Assert.Equal("""{"to": "PUBLISHED", "from": "HIDDEN", "reasonCode": null}""", audits[2].Diff);
        var events = await EventsAsync(published.BranchId);
        Assert.Equal([("PUBLISHED", version - 1), ("HIDDEN", version), ("PUBLISHED", version + 1)],
            events.Select(sent => (sent.Status, sent.SourceVersion)));
        Assert.All(events, sent => Assert.Equal(["status"], sent.ChangedFields));
    }

    [Fact]
    public async Task Only_a_published_branch_is_hidden()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);

        var response = await ChangeAsync(host, ready.Owner.Token, ready.Branch, "unpublish", "OTHER");

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "invalid_state_transition");
        Assert.Empty(await AuditsAsync(ready.BranchId));
    }

    [Theory]
    [InlineData("unpublish", "MOVED")]
    [InlineData("unpublish", null)]
    [InlineData("archive", "TEMPORARILY_CLOSED")]
    [InlineData("archive", "Shop closed after Diwali")]
    public async Task A_reason_must_be_one_of_the_actions_codes(string action, string? reason)
    {
        // DEC-051: codes only, so no free text reaches the audit row.
        await using var host = Host();
        var published = await PublishedBranchAsync(host);

        var response = await ChangeAsync(host, published.Owner.Token, published.Branch, action, reason);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed");
        Assert.Equal("PUBLISHED", (await ReadAsync(host, published.Owner.Token, published.BranchId))
            .GetProperty("status").GetString());
    }

    [Fact]
    public async Task An_archived_branch_is_gone_from_the_provider_api_and_its_private_address_deleted()
    {
        // PROV-04.3: the rows stay as history; S-3: the private address doesn't outlive the branch.
        await using var host = Host();
        var published = await PublishedBranchAsync(host);
        var path = $"{Branches}/{published.BranchId}";

        var response = await ChangeAsync(host, published.Owner.Token, published.Branch, "archive",
            "CLOSED_PERMANENTLY");
        var archivedAgain = await ChangeAsync(host, published.Owner.Token, published.Branch, "archive", "OTHER");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        await AssertProblemAsync(archivedAgain, HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(await host.SendAsync(HttpMethod.Get, path, published.Owner.Token),
            HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(await PatchAsync(host, published.Owner.Token, published.Branch,
            new { name = "Ravi Plumbing Works" }), HttpStatusCode.NotFound, "not_found");
        await AssertProblemAsync(await PublishAsync(host, published.Owner.Token, published.Branch),
            HttpStatusCode.NotFound, "not_found");
        Assert.Equal(("ARCHIVED", true, 0), (
            await ScalarAsync<string>("SELECT status FROM provider.branches WHERE id = @id", published.BranchId),
            await ScalarAsync<bool>("SELECT archived_at IS NOT NULL FROM provider.branches WHERE id = @id",
                published.BranchId),
            await ScalarAsync<int>("SELECT count(*)::int FROM provider.branch_private_addresses WHERE branch_id = @id",
                published.BranchId)));
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT count(*)::int FROM provider.v_public_branches WHERE branch_id = @id", published.BranchId));
        var audit = (await AuditsAsync(published.BranchId))[^1];
        Assert.Equal("BRANCH_ARCHIVED", audit.Action);
        Assert.Equal("""{"to": "ARCHIVED", "from": "PUBLISHED", "reasonCode": "CLOSED_PERMANENTLY"}""", audit.Diff);
        var sent = (await EventsAsync(published.BranchId))[^1];
        Assert.Equal(("ARCHIVED", published.Branch.GetProperty("version").GetInt32() + 1),
            (sent.Status, sent.SourceVersion));
    }

    [Fact]
    public async Task Archiving_a_draft_tells_search_nothing()
    {
        // Design §16.2: only a branch public before or after a write has anything to tell Search.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);

        var response = await ChangeAsync(host, ready.Owner.Token, ready.Branch, "archive", "DUPLICATE");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("BRANCH_ARCHIVED", Assert.Single(await AuditsAsync(ready.BranchId)).Action);
        Assert.Empty(await EventsAsync(ready.BranchId));
    }
}
