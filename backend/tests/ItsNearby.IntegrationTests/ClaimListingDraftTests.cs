using System.Net;
using System.Text.Json;
using Dapper;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-119 slice 7 (design §4; PROV-02.1, INV-04, AC-PROV-02): what a claimant prepares for the listing they claim. It
/// is theirs alone, it changes nothing that customers see, and after the approval their own Save publishes it.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ClaimListingDraftTests(PostgresFixture database) : IAsyncLifetime
{
    private static readonly object Prepared = new
    {
        displayName = " Closed Plumbing & Sons ", description = "Taps, pipes and geysers.",
        website = "https://closed-plumbing.example.in"
    };

    private static readonly object Approve = new { decision = "APPROVE", reasonCode = "DOCUMENTS_VERIFIED" };

    public async Task InitializeAsync()
    {
        await WriteAsync(database.DataSource);
        await EvidenceFiles.DeleteAllAsync(database);
        await ExecuteAsync("""
            UPDATE provider.businesses SET description = 'Plumber near the lake', website_url = 'https://old.example.in'
            WHERE id = @id::uuid
            """, new { id = ClosedBusiness });
    }

    public async Task DisposeAsync()
    {
        await DeleteAsync(database.DataSource);
        await EvidenceFiles.DeleteAllAsync(database);
    }

    [Fact]
    public async Task A_claim_on_a_listing_starts_from_the_listings_words_and_one_on_an_own_business_has_none()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimOnListingAsync(host, claimant);
        var ownClaim = await host.ClaimAsync(claimant, await host.CreateDraftAsync(claimant), null);

        var draft = (await ClaimAsync(host, claimant, claimId)).GetProperty("listingDraft");

        // Customers see no website on a listing without an owner (ST-121), so the claimant isn't told it either.
        Assert.Equal(("Closed Plumbing", "Plumber near the lake", null), WordsOf(draft));
        Assert.False(draft.TryGetProperty("keptAt", out _));
        Assert.False(draft.TryGetProperty("version", out _));
        Assert.False((await ProviderApiTestHost.JsonAsync(ownClaim)).TryGetProperty("listingDraft", out _));
    }

    [Theory]
    [InlineData("publication_status = 'HIDDEN'")]
    [InlineData("operational_status = 'SUSPENDED', suspended_from_status = 'ACTIVE', suspension_reason = 'FRAUD'")]
    public async Task A_listing_customers_cannot_read_gives_its_name_alone_and_takes_a_draft(string change)
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimOnListingAsync(host, claimant);
        await ExecuteAsync($"UPDATE provider.businesses SET {change} WHERE id = @id::uuid",
            new { id = ClosedBusiness });

        var draft = (await ClaimAsync(host, claimant, claimId)).GetProperty("listingDraft");

        Assert.Equal(("Closed Plumbing", null, null), WordsOf(draft));
        Assert.Equal(HttpStatusCode.OK, (await KeepAsync(host, claimant, claimId, Prepared)).StatusCode);
    }

    [Fact]
    public async Task What_is_kept_is_the_claimants_alone_and_the_listing_stays_as_it_was()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        var publicBefore = await PublicListingAsync(host);
        var eventsBefore = await EventsAsync();

        var kept = await KeepAsync(host, claim.ClaimantToken, claim.ClaimId, Prepared);

        Assert.Equal(HttpStatusCode.OK, kept.StatusCode);
        var answer = await ProviderApiTestHost.JsonAsync(kept);
        var onPage = (await ClaimAsync(host, claim.ClaimantToken, claim.ClaimId)).GetProperty("listingDraft");
        Assert.All([answer, onPage], draft =>
        {
            Assert.Equal(("Closed Plumbing & Sons", "Taps, pipes and geysers.", "https://closed-plumbing.example.in"),
                WordsOf(draft));
            Assert.Equal(1, draft.GetProperty("version").GetInt32());
            Assert.InRange(draft.GetProperty("keptAt").GetDateTimeOffset(), DateTimeOffset.UtcNow.AddMinutes(-5),
                DateTimeOffset.UtcNow.AddMinutes(5));
        });
        // AC-PROV-02, INV-04: customers see the listing as it was, and nothing tells the search or the web otherwise.
        Assert.Equal(publicBefore, await PublicListingAsync(host));
        Assert.Equal(eventsBefore, await EventsAsync());
        // Design §4.1: staff are shown nothing of it, and nobody else finds it.
        var staffsCase = await steps.JsonAsync(moderator.Token, steps.CasePath(claim));
        Assert.DoesNotContain("geysers", staffsCase.GetRawText());
        Assert.DoesNotContain("Closed Plumbing & Sons", staffsCase.GetRawText());
        var stranger = await host.SignInAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await KeepAsync(host, stranger, claim.ClaimId, Prepared)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ThrowAwayAsync(host, stranger, claim.ClaimId)).StatusCode);
        Assert.Equal(1, await DraftsOfAsync(claim.ClaimId));
    }

    [Theory]
    [InlineData(null, null, null, "displayName", "too_short")]
    [InlineData("A", null, null, "displayName", "too_short")]
    [InlineData("Two\nlines", null, null, "displayName", "invalid")]
    [InlineData("Call 98450 12345", null, null, "displayName", "contact_details_not_allowed")]
    [InlineData("Closed Plumbing", "Call 98450 12345", null, "description", "contact_details_not_allowed")]
    [InlineData("Closed Plumbing", null, "http://plumbing.example.in", "website", "https_required")]
    public async Task What_could_not_be_saved_later_is_not_kept(string? displayName, string? description,
        string? website, string field, string code)
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimOnListingAsync(host, claimant);

        var refused = await KeepAsync(host, claimant, claimId, new { displayName, description, website });

        var error = Assert.Single((await ProviderApiTestHost.JsonAsync(refused)).GetProperty("errors")
            .EnumerateArray());
        Assert.Equal((field, code), (error.GetProperty("field").GetString(), error.GetProperty("code").GetString()));
        Assert.Equal(0, await DraftsOfAsync(claimId));
    }

    [Fact]
    public async Task A_kept_draft_is_replaced_only_at_the_version_that_was_read()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimOnListingAsync(host, claimant);
        var shorter = new { displayName = "Closed Plumbing", description = "  " };

        var noneYet = await KeepAsync(host, claimant, claimId, shorter, version: 1);
        await KeepAsync(host, claimant, claimId, Prepared);
        var withoutVersion = await KeepAsync(host, claimant, claimId, shorter);
        var oldVersion = await KeepAsync(host, claimant, claimId, shorter, version: 7);
        var draftBefore = (await ClaimAsync(host, claimant, claimId)).GetProperty("listingDraft");
        var replaced = await KeepAsync(host, claimant, claimId, shorter, version: 1);

        Assert.Equal((HttpStatusCode)412, noneYet.StatusCode);
        Assert.Equal((HttpStatusCode)428, withoutVersion.StatusCode);
        Assert.Equal("precondition_required", await AuthTestHost.ErrorCodeOf(withoutVersion));
        Assert.Equal((HttpStatusCode)412, oldVersion.StatusCode);
        Assert.Equal("version_conflict", await AuthTestHost.ErrorCodeOf(oldVersion));
        Assert.Equal("Taps, pipes and geysers.", draftBefore.GetProperty("description").GetString());
        var answer = await ProviderApiTestHost.JsonAsync(replaced);
        Assert.Equal(("Closed Plumbing", null, null), WordsOf(answer)); // whole: what is left out is empty
        Assert.Equal(2, answer.GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task Of_two_devices_that_keep_the_first_draft_at_once_one_is_told()
    {
        // CS-48: both wait for the claim's row, and the second finds the first one's draft.
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimOnListingAsync(host, claimant);
        await using var holder = await database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("SELECT 1 FROM provider.claims WHERE id = @claimId FOR UPDATE", new { claimId },
            holding);

        var both = new[] { KeepAsync(host, claimant, claimId, Prepared), KeepAsync(host, claimant, claimId, Prepared) };
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(database.DataSource, holder.ProcessID, waiting: 2));
        await holding.CommitAsync();

        var answers = (await Task.WhenAll(both)).Select(response => (int)response.StatusCode).Order();
        Assert.Equal([200, 428], answers);
        Assert.Equal(1, await DraftsOfAsync(claimId));
    }

    [Fact]
    public async Task Nothing_is_kept_on_a_claim_that_was_decided_meanwhile()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimOnListingAsync(host, claimant);
        await using var decider = await database.DataSource.OpenConnectionAsync();
        await using var deciding = await decider.BeginTransactionAsync();
        await decider.ExecuteAsync("UPDATE provider.claims SET status = 'APPROVED' WHERE id = @claimId",
            new { claimId }, deciding);

        var keeping = KeepAsync(host, claimant, claimId, Prepared);
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(database.DataSource, decider.ProcessID, waiting: 1));
        await deciding.CommitAsync();

        Assert.Equal("invalid_state_transition", await AuthTestHost.ErrorCodeOf(await keeping));
        Assert.Equal(0, await DraftsOfAsync(claimId));
    }

    [Theory]
    [InlineData("SUBMITTED", true)]
    [InlineData("IN_REVIEW", true)]
    [InlineData("INFO_REQUESTED", true)]
    [InlineData("APPEALED", true)]
    [InlineData("REJECTED", false)]
    [InlineData("APPROVED", false)]
    [InlineData("REVOKED", false)]
    [InlineData("WITHDRAWN", false)]
    [InlineData("EXPIRED", false)]
    public async Task Only_an_open_claim_takes_a_draft_and_a_closed_one_can_still_lose_it(string status, bool takesIt)
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimOnListingAsync(host, claimant);
        await KeepAsync(host, claimant, claimId, Prepared);
        await ExecuteAsync("UPDATE provider.claims SET status = @status WHERE id = @claimId", new { status, claimId });

        var isOnPage = (await ClaimAsync(host, claimant, claimId)).TryGetProperty("listingDraft", out _);
        var keptAgain = await KeepAsync(host, claimant, claimId, Prepared, version: 1);
        var draftsBefore = await DraftsOfAsync(claimId);
        var thrownAway = await ThrowAwayAsync(host, claimant, claimId);
        var again = await ThrowAwayAsync(host, claimant, claimId);

        Assert.Equal(takesIt, isOnPage);
        Assert.Equal(takesIt ? HttpStatusCode.OK : HttpStatusCode.UnprocessableEntity, keptAgain.StatusCode);
        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NoContent), (thrownAway.StatusCode, again.StatusCode));
        Assert.Equal((1, 0), (draftsBefore, await DraftsOfAsync(claimId)));
    }

    [Fact]
    public async Task A_claim_on_an_own_new_business_takes_no_draft()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var created = await host.ClaimAsync(claimant, await host.CreateDraftAsync(claimant), null);
        var claimId = (await ProviderApiTestHost.JsonAsync(created)).GetProperty("id").GetGuid();

        var refused = await KeepAsync(host, claimant, claimId, Prepared);

        Assert.Equal("invalid_state_transition", await AuthTestHost.ErrorCodeOf(refused));
    }

    [Fact]
    public async Task The_approval_publishes_nothing_and_the_owner_finds_the_draft_with_their_business()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        await KeepAsync(host, claim.ClaimantToken, claim.ClaimId, Prepared);

        var approved = await steps.DecideAsync((await steps.StaffAsync()).Token, claim, Approve);
        await steps.GrantBusinessRoleAsync(claim.ClaimantId, Guid.Parse(ClosedBusiness));
        var coOwner = await host.SignInAsUserAsync();
        await steps.GrantBusinessRoleAsync(coOwner.UserId, Guid.Parse(ClosedBusiness));

        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var listing = await PublicListingAsync(host);
        Assert.Contains("Plumber near the lake", listing);
        Assert.DoesNotContain("geysers", listing);
        var business = await BusinessAsync(host, claim.ClaimantToken);
        Assert.Equal("Plumber near the lake", business.GetProperty("description").GetString());
        var draft = business.GetProperty("claimDraft");
        Assert.Equal(claim.ClaimId, draft.GetProperty("claimId").GetGuid());
        Assert.Equal(("Closed Plumbing & Sons", "Taps, pipes and geysers.", "https://closed-plumbing.example.in"),
            WordsOf(draft));
        Assert.True(draft.TryGetProperty("keptAt", out _));
        // The claimant's own words, not the business's: another owner isn't given them.
        Assert.False((await BusinessAsync(host, coOwner.Token)).TryGetProperty("claimDraft", out _));

        await ThrowAwayAsync(host, claim.ClaimantToken, claim.ClaimId);
        Assert.False((await BusinessAsync(host, claim.ClaimantToken)).TryGetProperty("claimDraft", out _));
    }

    [Theory]
    [InlineData("UPDATE identity.role_assignments SET role = 'CATALOG_EDITOR', branch_id = '" + BranchOfClosed
                + "' WHERE user_id = @ClaimantId")]
    [InlineData("UPDATE provider.claims SET status = 'REVOKED' WHERE id = @ClaimId")]
    public async Task Someone_who_may_no_longer_change_the_business_is_not_given_the_draft(string change)
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        await KeepAsync(host, claim.ClaimantToken, claim.ClaimId, Prepared);
        await steps.DecideAsync((await steps.StaffAsync()).Token, claim, Approve);
        await steps.GrantBusinessRoleAsync(claim.ClaimantId, Guid.Parse(ClosedBusiness));
        await steps.ExecuteAsync(change, claim);

        var business = await BusinessAsync(host, claim.ClaimantToken);

        Assert.False(business.TryGetProperty("claimDraft", out _));
        Assert.Equal(1, await DraftsOfAsync(claim.ClaimId));
    }

    [Fact]
    public async Task What_the_claimant_wrote_in_their_own_draft_goes_with_the_claim_that_staff_link()
    {
        // Design §4.5: the link archives their business draft, which nobody can open any more.
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedDraftClaimAsync();
        await steps.ExecuteAsync("""
            UPDATE provider.businesses
            SET description = 'Written before the link', website_url = 'https://mine.example.in'
            WHERE id = (SELECT business_id FROM provider.claims WHERE id = @ClaimId)
            """, claim);
        var publicBefore = await PublicListingAsync(host);

        var linked = await steps.CaseActionAsync((await steps.StaffAsync()).Token, claim, "link",
            new { businessId = ClosedBusiness, note = "The same shop." });

        Assert.Equal(HttpStatusCode.OK, linked.StatusCode);
        var draft = (await ClaimAsync(host, claim.ClaimantToken, claim.ClaimId)).GetProperty("listingDraft");
        Assert.Equal(("Closed Plumbing", "Written before the link", "https://mine.example.in"), WordsOf(draft));
        Assert.Equal(1, draft.GetProperty("version").GetInt32());
        Assert.Equal(publicBefore, await PublicListingAsync(host));
    }

    private static async Task<Guid> ClaimOnListingAsync(ProviderApiTestHost host, string claimant)
    {
        var created = await host.ClaimAsync(claimant, ClosedBusiness, "RECLAIM_UNMANAGED");
        return (await ProviderApiTestHost.JsonAsync(created)).GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> KeepAsync(ProviderApiTestHost host, string token, Guid claimId,
        object words, int? version = null) =>
        host.SendAsync(HttpMethod.Put, $"/v1/provider/claims/{claimId}/listing-draft", token, words,
            version is null ? null : new Dictionary<string, string> { ["If-Match"] = $"\"{version}\"" });

    private static Task<HttpResponseMessage> ThrowAwayAsync(ProviderApiTestHost host, string token, Guid claimId) =>
        host.SendAsync(HttpMethod.Delete, $"/v1/provider/claims/{claimId}/listing-draft", token);

    private static async Task<JsonElement> ClaimAsync(ProviderApiTestHost host, string token, Guid claimId) =>
        await ProviderApiTestHost.JsonAsync(await host.SendAsync(HttpMethod.Get, $"/v1/provider/claims/{claimId}",
            token));

    private static async Task<JsonElement> BusinessAsync(ProviderApiTestHost host, string token) =>
        await ProviderApiTestHost.JsonAsync(await host.SendAsync(HttpMethod.Get,
            $"/v1/provider/businesses/{ClosedBusiness}", token));

    private static async Task<string> PublicListingAsync(ProviderApiTestHost host) =>
        await OkTextAsync(host, $"/v1/branches/{BranchOfClosed}") + await OkTextAsync(host,
            $"/v1/businesses/{ClosedBusiness}");

    private static async Task<string> OkTextAsync(ProviderApiTestHost host, string path)
    {
        var response = await host.Auth.Client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    private static (string?, string?, string?) WordsOf(JsonElement draft) =>
        (draft.GetProperty("displayName").GetString(), draft.GetProperty("description").GetString(),
            draft.GetProperty("website").GetString());

    private async Task<int> EventsAsync()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>("SELECT count(*) FROM platform.outbox_events");
    }

    private async Task<int> DraftsOfAsync(Guid claimId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM provider.claim_listing_drafts WHERE claim_id = @claimId", new { claimId });
    }

    private async Task ExecuteAsync(string sql, object parameters)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, parameters);
    }
}
