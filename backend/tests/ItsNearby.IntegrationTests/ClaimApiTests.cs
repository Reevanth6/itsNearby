using System.Net;
using Dapper;
using Npgsql;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-050 slice 1: claims (API-40.18, 40.20 withdraw, 40.21; PROV-01.2–01.3, SM-02, INV-04, AC-PROV-02; security
/// review ST-050 S-1). The seeded "Closed Plumbing" is a published, unverified, UNMANAGED listing (a reclaim) and
/// "Sharma Plumbing" a VERIFIED one.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ClaimApiTests(PostgresFixture database) : IAsyncLifetime
{
    public Task InitializeAsync() => WriteAsync(database.DataSource);

    public Task DisposeAsync() => DeleteAsync(database.DataSource);

    [Fact]
    public async Task A_claim_on_my_draft_starts_as_a_draft_with_its_history_and_the_evidence_it_needs()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(claimant);

        var response = await host.ClaimAsync(claimant, businessId, "NEW_BUSINESS_VERIFICATION");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var claim = await ProviderApiTestHost.JsonAsync(response);
        Assert.Equal("DRAFT", claim.GetProperty("status").GetString());
        Assert.Equal(businessId, claim.GetProperty("target").GetProperty("businessId").GetString());
        Assert.Equal("DRAFT", claim.GetProperty("history")[0].GetProperty("status").GetString());
        Assert.Equal(2, claim.GetProperty("requiredEvidence").GetArrayLength());
        Assert.False(claim.GetProperty("appealable").GetBoolean());
        Assert.Equal($"/v1/provider/claims/{claim.GetProperty("id").GetString()}",
            response.Headers.Location?.ToString());
    }

    [Fact]
    public async Task A_pending_claim_leaves_the_public_listing_unchanged()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var before = await (await host.Auth.Client.GetAsync($"/v1/businesses/{ClosedBusiness}")).Content
            .ReadAsStringAsync();

        var response = await host.ClaimAsync(claimant, ClosedBusiness, "RECLAIM_UNMANAGED");
        var after = await (await host.Auth.Client.GetAsync($"/v1/businesses/{ClosedBusiness}")).Content
            .ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(before, after); // AC-PROV-02, INV-04
    }

    [Fact]
    public async Task A_verified_listing_is_not_claimed_but_transferred()
    {
        await using var host = new ProviderApiTestHost(database);

        var response = await host.ClaimAsync(await host.SignInAsync(), MainBusiness, "CLAIM_EXISTING");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("ownership_transfer_required", await AuthTestHost.ErrorCodeOf(response));
    }

    [Theory]
    [InlineData(HiddenBusiness)]
    [InlineData(SuspendedBusiness)]
    [InlineData(ArchivedBusiness)]
    [InlineData("0194c040-0000-7000-8000-0000000000ff")]
    public async Task A_business_the_caller_cannot_see_is_not_found(string businessId)
    {
        await using var host = new ProviderApiTestHost(database);

        var response = await host.ClaimAsync(await host.SignInAsync(), businessId, "CLAIM_EXISTING");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Someone_elses_draft_and_claim_are_not_found()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var stranger = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(claimant);
        var claimId = await ClaimIdAsync(host, claimant, businessId, "NEW_BUSINESS_VERIFICATION");

        var claimOnTheirDraft = await host.ClaimAsync(stranger, businessId, "NEW_BUSINESS_VERIFICATION");
        var read = await host.SendAsync(HttpMethod.Get, $"/v1/provider/claims/{claimId}", stranger);
        var withdraw = await host.PostAsync($"/v1/provider/claims/{claimId}/withdraw", stranger);
        var list = await ProviderApiTestHost.JsonAsync(
            await host.SendAsync(HttpMethod.Get, "/v1/provider/claims", stranger));

        Assert.Equal(HttpStatusCode.NotFound, claimOnTheirDraft.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, withdraw.StatusCode);
        Assert.Equal(0, list.GetProperty("items").GetArrayLength());
        Assert.Equal("DRAFT", await StatusOfAsync(claimId));
    }

    [Fact]
    public async Task The_claim_type_must_fit_the_business()
    {
        await using var host = new ProviderApiTestHost(database);

        var response = await host.ClaimAsync(await host.SignInAsync(), ClosedBusiness, "CLAIM_EXISTING");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_claim_without_a_type_takes_the_one_its_business_takes()
    {
        // ST-053 §28.1 A1: the web can't tell an unmanaged listing from another, so it leaves the type out.
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var draftId = await host.CreateDraftAsync(claimant, "Asha Stores");

        var unmanaged = await host.ClaimAsync(claimant, ClosedBusiness, null);
        var draft = await host.ClaimAsync(claimant, draftId, null);

        Assert.Equal(("RECLAIM_UNMANAGED", "NEW_BUSINESS_VERIFICATION"),
            ((await ProviderApiTestHost.JsonAsync(unmanaged)).GetProperty("claimType").GetString(),
                (await ProviderApiTestHost.JsonAsync(draft)).GetProperty("claimType").GetString()));
    }

    [Fact]
    public async Task A_second_open_claim_on_one_business_is_refused_until_the_first_is_withdrawn()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, claimant, ClosedBusiness, "RECLAIM_UNMANAGED");

        var second = await host.ClaimAsync(claimant, ClosedBusiness, "RECLAIM_UNMANAGED");
        var withdrawn = await host.PostAsync($"/v1/provider/claims/{claimId}/withdraw", claimant);
        var again = await host.PostAsync($"/v1/provider/claims/{claimId}/withdraw", claimant);
        var third = await host.ClaimAsync(claimant, ClosedBusiness, "RECLAIM_UNMANAGED");

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("claim_already_open", await AuthTestHost.ErrorCodeOf(second));
        var claim = await ProviderApiTestHost.JsonAsync(withdrawn);
        Assert.Equal("WITHDRAWN", claim.GetProperty("status").GetString());
        Assert.Equal(["DRAFT", "WITHDRAWN"],
            claim.GetProperty("history").EnumerateArray().Select(entry => entry.GetProperty("status").GetString()));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, again.StatusCode);
        Assert.Equal("invalid_state_transition", await AuthTestHost.ErrorCodeOf(again));
        Assert.Equal(HttpStatusCode.Created, third.StatusCode);
    }

    [Fact]
    public async Task A_fourth_open_claim_is_refused()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        for (var draft = 0; draft < 3; draft++)
            await ClaimIdAsync(host, claimant, await host.CreateDraftAsync(claimant), "NEW_BUSINESS_VERIFICATION");

        var fourth = await host.ClaimAsync(claimant, ClosedBusiness, "RECLAIM_UNMANAGED");

        Assert.Equal(HttpStatusCode.Conflict, fourth.StatusCode);
        Assert.Equal("conflict", await AuthTestHost.ErrorCodeOf(fourth));
    }

    [Fact]
    public async Task Two_claims_raced_for_the_last_open_place_give_one_claim()
    {
        // CS-48: both creates count 2 open claims unless the claimant lock makes the second wait.
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        for (var draft = 0; draft < 2; draft++)
            await ClaimIdAsync(host, claimant, await host.CreateDraftAsync(claimant), "NEW_BUSINESS_VERIFICATION");
        var lastDraft = await host.CreateDraftAsync(claimant);

        var answers = await Task.WhenAll(
            host.ClaimAsync(claimant, lastDraft, "NEW_BUSINESS_VERIFICATION"),
            host.ClaimAsync(claimant, ClosedBusiness, "RECLAIM_UNMANAGED"));

        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.Created);
        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.Conflict);
    }

    public static TheoryData<object> BadClaims => new()
    {
        new { claimType = "CLAIM_EXISTING", externalPlaceId = Guid.NewGuid(), relationship = "OWNER" },
        new { claimType = "RECLAIM_UNMANAGED", relationship = "OWNER" },
        new { claimType = "RECLAIM_UNMANAGED", businessId = ClosedBusiness },
        new { claimType = "RECLAIM_UNMANAGED", businessId = ClosedBusiness, relationship = "FRIEND" },
        new
        {
            claimType = "RECLAIM_UNMANAGED", businessId = ClosedBusiness, relationship = "OWNER",
            note = new string('x', 1001)
        }
    };

    [Theory]
    [MemberData(nameof(BadClaims))]
    public async Task A_bad_claim_is_refused(object body)
    {
        await using var host = new ProviderApiTestHost(database);

        var response = await host.PostAsync("/v1/provider/claims", await host.SignInAsync(), body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_managed_unverified_listing_is_claimed_as_existing_and_read_back_with_its_note()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        await using (var connection = await database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync("""
                INSERT INTO provider.businesses (id, display_name, slug, source, publication_status,
                  management_status, primary_category_id)
                VALUES (@id::uuid, 'Managed Plumbing', 'st050-managed', 'FIRST_PARTY', 'PUBLISHED', 'MANAGED',
                  @Plumbing::uuid)
                """, new { id = ManagedBusiness, Plumbing });

        var created = await host.PostAsync("/v1/provider/claims", claimant, new
        {
            claimType = "CLAIM_EXISTING", businessId = ManagedBusiness, relationship = "AUTHORIZED_REPRESENTATIVE",
            note = "  I run the shop for my father.  "
        });
        var id = (await ProviderApiTestHost.JsonAsync(created)).GetProperty("id").GetString();
        var read = await host.SendAsync(HttpMethod.Get, $"/v1/provider/claims/{id}", claimant);
        var unknown = await host.SendAsync(HttpMethod.Get, $"/v1/provider/claims/{Guid.NewGuid()}", claimant);
        var badCursor = await host.SendAsync(HttpMethod.Get, "/v1/provider/claims?cursor=nope", claimant);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("AUTHORIZED_REPRESENTATIVE",
            (await ProviderApiTestHost.JsonAsync(read)).GetProperty("relationship").GetString());
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badCursor.StatusCode);
        Assert.Equal("invalid_cursor", await AuthTestHost.ErrorCodeOf(badCursor));
    }

    // Seeded by the test above; its id is in ProfileSeed's range, so ProfileSeed deletes it.
    private const string ManagedBusiness = "0194c040-0000-7000-8000-000000000050";

    [Fact]
    public async Task The_claim_list_pages_newest_first()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var first = await ClaimIdAsync(host, claimant, ClosedBusiness, "RECLAIM_UNMANAGED");
        var second = await ClaimIdAsync(host, claimant, await host.CreateDraftAsync(claimant),
            "NEW_BUSINESS_VERIFICATION");

        var page = await ProviderApiTestHost.JsonAsync(
            await host.SendAsync(HttpMethod.Get, "/v1/provider/claims?limit=1", claimant));
        var next = await ProviderApiTestHost.JsonAsync(await host.SendAsync(HttpMethod.Get,
            $"/v1/provider/claims?limit=1&cursor={page.GetProperty("nextCursor").GetString()}", claimant));

        Assert.Equal(second, page.GetProperty("items")[0].GetProperty("id").GetString());
        Assert.Equal(first, next.GetProperty("items")[0].GetProperty("id").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, next.GetProperty("nextCursor").ValueKind);
    }

    [Fact]
    public async Task Claim_history_cannot_be_changed()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimId = await ClaimIdAsync(host, await host.SignInAsync(), ClosedBusiness, "RECLAIM_UNMANAGED");
        await using var connection = await database.DataSource.OpenConnectionAsync();

        await Assert.ThrowsAsync<PostgresException>(() => connection.ExecuteAsync(
            "UPDATE provider.claim_status_history SET to_status = 'APPROVED' WHERE claim_id = @id",
            new { id = Guid.Parse(claimId) }));
    }

    private static async Task<string> ClaimIdAsync(ProviderApiTestHost host, string claimant, string businessId,
        string claimType)
    {
        var response = await host.ClaimAsync(claimant, businessId, claimType);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ProviderApiTestHost.JsonAsync(response)).GetProperty("id").GetString()!;
    }

    private async Task<string?> StatusOfAsync(string claimId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<string>("SELECT status FROM provider.claims WHERE id = @id",
            new { id = Guid.Parse(claimId) });
    }
}
