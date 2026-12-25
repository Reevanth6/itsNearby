using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Contracts;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Search;
using ItsNearby.SharedKernel;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-032 (design §5, §6): a stranger claims a shop that lost its owner, a platform admin decides, and the new owner
/// gets the shop without anything of the last one. Meanwhile the last owner's staff lose their roles, and search and
/// the web follow.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OwnerlessReclaimTests(PostgresFixture database) : OwnerlessBusinessTestBase(database)
{
    private static readonly object Approve = new { decision = "APPROVE", reasonCode = "DOCUMENTS_VERIFIED" };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_stranger_claims_it_and_a_platform_admin_approves_the_new_owner(bool withPhoneMatch)
    {
        // S-9: HIGH_RISK whatever proves it. Before BUG-032 the claim was refused: ownership_transfer_required.
        await EvidenceFiles.DeleteAllAsync(Database);
        await using var host = Host();
        var steps = new VerificationSteps(host, Database);
        var shop = await ManagedShopAsync(host);
        await ExecuteAsync("UPDATE provider.businesses SET legal_name = 'Meera Krishnan' WHERE id = @id",
            shop.BusinessId);
        var fan = await PublishedFanAsync(host, shop);
        await LeaveAsync(shop.Owner.UserId);
        var leftAt = await ChangedAtAsync(shop.BusinessId);
        var history = await OfferAsync(host, fan);

        var claim = await steps.SubmittedClaimOnAsync(shop.BusinessId, "RECLAIM_UNMANAGED", withPhoneMatch);
        var queue = await steps.ScalarAsync<string>(
            "SELECT queue FROM provider.verification_cases WHERE id = @CaseId", claim);
        var moderator = await steps.StaffAsync();
        var refused = await steps.DecideAsync(moderator.Token, claim, Approve);
        var admin = await steps.AdminAsync();
        // The decision comes after the shop lost its owner, on the API's clock too.
        host.Auth.Clock.Advance(TimeSpan.FromMinutes(2));
        var approved = await steps.DecideAsync(admin.Token, claim, Approve);
        await DeliverAsync(new OwnerRoleGrant(new UuidV7Generator(), TestAudit.Log),
            await StoredEventAsync("ProviderVerified", shop.BusinessId));

        Assert.Equal(("HIGH_RISK", HttpStatusCode.Forbidden, HttpStatusCode.OK),
            (queue, refused.StatusCode, approved.StatusCode));
        Assert.Equal("VERIFIED MANAGED PUBLISHED ACTIVE", await StateAsync(shop.BusinessId));
        // S-9 of ST-060: the last owner's confirmations end here; the page no longer says it may be out of date.
        Assert.True(await ChangedAtAsync(shop.BusinessId) > leftAt);
        Assert.False((await PublicProfileAsync(host, shop.BranchId)).TryGetProperty("staleDataNotice", out _));
        var business = await ProviderApiTestHost.JsonAsync(await host.SendAsync(HttpMethod.Get,
            $"/v1/provider/businesses/{shop.BusinessId}", claim.ClaimantToken));
        var branch = await ReadAsync(host, claim.ClaimantToken, shop.BranchId);
        Assert.DoesNotContain("Krishnan", business.GetRawText());
        Assert.Empty(branch.GetProperty("contacts").EnumerateArray());
        // S-9 of ST-060: the price is history while nobody manages the shop, with its date (DEC-073 item 4), and the
        // new owner has confirmed neither it nor the stock.
        var reclaimed = await OfferAsync(host, fan);
        Assert.Equal(("STALE", true, false), history);
        Assert.Equal(("STALE", false, true), reclaimed);
        // The new owner's edits work again.
        await PutOkAsync(host, claim.ClaimantToken, branch, "contacts", PhoneContacts());
        await EvidenceFiles.DeleteAllAsync(Database);
    }

    [Fact]
    public async Task A_first_approval_sets_no_cut_off()
    {
        // A-2: the creator's own confirmations count from the first day (ST-060 §23.7).
        await EvidenceFiles.DeleteAllAsync(Database);
        await using var host = new ProviderApiTestHost(Database);
        var steps = new VerificationSteps(host, Database);
        var claim = await steps.SubmittedDraftClaimAsync();
        var admin = await steps.AdminAsync();

        var approved = await steps.DecideAsync(admin.Token, claim, Approve);

        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        Assert.Equal("MANAGED true", await steps.ScalarAsync<string>("""
            SELECT management_status || ' ' || (management_changed_at IS NULL) FROM provider.businesses
            WHERE id = (SELECT business_id FROM provider.claims WHERE id = @ClaimId)
            """, claim));
        await EvidenceFiles.DeleteAllAsync(Database);
    }

    [Fact]
    public async Task The_last_owners_staff_lose_their_roles_and_the_next_owners_keep_theirs()
    {
        // DEC-052 item 7: a late run ends only the roles given before the shop lost its owner.
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        var manager = await host.SignInAsUserAsync();
        var editor = await host.SignInAsUserAsync();
        var businessId = shop.BusinessId.ToString();
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", businessId, shop.BranchId);
        await GrantAsync(editor.UserId, "CATALOG_EDITOR", businessId, shop.BranchId);
        await LeaveAsync(shop.Owner.UserId);
        var unmanaged = await StoredEventAsync("BusinessManagementChanged", shop.BusinessId);
        // Before their role ends, a manager can put nothing back on the page (A-1).
        var write = await PutAsync(host, manager.Token, await ReadAsync(host, manager.Token, shop.BranchId),
            "contacts", PhoneContacts());
        var newManager = await host.SignInAsUserAsync();
        await GrantAsync(newManager.UserId, "BRANCH_MANAGER", businessId, shop.BranchId);

        await DeliverAsync(RoleConsumer(), unmanaged);
        await DeliverAsync(RoleConsumer(), unmanaged);

        await AssertProblemAsync(write, HttpStatusCode.UnprocessableEntity, "business_unmanaged");
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        Assert.Equal(["REVOKED BUSINESS_UNMANAGED", "REVOKED BUSINESS_UNMANAGED", "ACTIVE"],
            await connection.QueryAsync<string>("""
                SELECT concat_ws(' ', status, revoke_reason) FROM identity.role_assignments
                WHERE business_id = @BusinessId AND user_id = ANY(@ids) ORDER BY array_position(@ids, user_id)
                """, new { shop.BusinessId, ids = new[] { manager.UserId, editor.UserId, newManager.UserId } }));
        Assert.Equal(["ROLE_REVOKED OWNERSHIP SERVICE"],
            await TestAudit.RowsAboutAsync(Database.DataSource, manager.UserId.ToString()));
    }

    [Fact]
    public async Task A_change_to_another_status_or_an_event_without_a_payload_ends_no_role()
    {
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        var manager = await host.SignInAsUserAsync();
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", shop.BusinessId.ToString(), shop.BranchId);

        await DeliverAsync(RoleConsumer(), Changed(shop.BusinessId,
            $$"""{"businessId":"{{shop.BusinessId}}","from":"UNMANAGED","to":"MANAGED","reasonCode":"TEST"}"""));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DeliverAsync(RoleConsumer(), Changed(shop.BusinessId, "null")));

        Assert.Equal("ACTIVE", await ScalarAsync<string>(
            "SELECT status FROM identity.role_assignments WHERE user_id = @id", manager.UserId));
    }

    [Fact]
    public async Task Search_and_the_web_follow_when_it_loses_its_owner()
    {
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        await ExecuteAsync("""
            INSERT INTO provider.branch_live_status (branch_id, status, set_by, set_at, expires_at)
            VALUES (@id, 'AVAILABLE', gen_random_uuid(), now(), now() + interval '2 hours')
            """, shop.BranchId);
        var published = Changed(shop.BranchId, "{}", "BranchUpdated");
        await DeliverAsync(Indexer(), published);
        await DeliverAsync(Availability(), published);
        var before = await SearchStateAsync(shop.BranchId);
        await LeaveAsync(shop.Owner.UserId);
        var unmanaged = await StoredEventAsync("BusinessManagementChanged", shop.BusinessId);

        await DeliverAsync(Indexer(), unmanaged);
        await DeliverAsync(Availability(), unmanaged);
        await DeliverAsync(new WebRevalidationConsumer(Scheduler()), unmanaged);

        Assert.Equal(("true MANAGED available", "false UNMANAGED"), (before, await SearchStateAsync(shop.BranchId)));
        Assert.Equal(1, await ScalarAsync<int>("""
            SELECT count(*)::int FROM platform.jobs WHERE type = 'provider.web-revalidate'
              AND payload ->> 'branchId' = @id::text
            """, shop.BranchId));
    }

    private static IntegrationEvent Changed(Guid aggregateId, string payload,
        string type = "BusinessManagementChanged") => new(Guid.CreateVersion7(), type, 1, "Business", aggregateId,
        DateTimeOffset.UtcNow, Guid.CreateVersion7(), CausationId: null, ActorUserId: null, payload);

    private static JobScheduler Scheduler() => new(new UuidV7Generator(), WorkerClock);

    private static SearchIndexer Indexer() =>
        new(new SearchDocumentWriter([new BranchDocumentSource(new BranchPlaces(new SearchCoverageOptions()))]),
            Scheduler(), new SearchIndexingOptions());

    private static BranchAvailabilityConsumer Availability() => new(
        new BranchAvailabilityWriter(new BranchAvailabilityReader(), new BranchAvailabilityOptions()), WorkerClock);

    /// <summary>A fan with a price and stock, on sale in the shop; its id.</summary>
    private async Task<Guid> PublishedFanAsync(ProviderApiTestHost host, ReadyBranch shop)
    {
        var categoryId = await ScalarAsync<Guid>("SELECT id FROM taxonomy.categories WHERE slug = 'fans'", Guid.Empty);
        var created = await CreatedAsync(await host.PostAsync("/v1/provider/offers", shop.Owner.Token, new
        {
            branchId = shop.BranchId,
            priceType = "FIXED",
            priceAmount = 2499,
            stockStatus = "IN_STOCK",
            publish = true,
            newItem = new { categoryId, kind = "PRODUCT", name = "Usha fan", brand = "Usha", model = "Striker" }
        }));
        return created.GetProperty("id").GetGuid();
    }

    /// <summary>What a guest reads of an offer: its price's freshness, whether it is dated, if stock shows.</summary>
    private static async Task<(string? Freshness, bool IsDated, bool HasStock)> OfferAsync(ProviderApiTestHost host,
        Guid offerId)
    {
        var offer = await ProviderApiTestHost.JsonAsync(await host.Auth.Client.GetAsync($"/v1/offers/{offerId}"));
        var price = offer.GetProperty("price");
        return (price.GetProperty("freshness").GetString(),
            price.TryGetProperty("confirmedAt", out var at) && at.ValueKind == JsonValueKind.String,
            offer.TryGetProperty("stock", out _));
    }

    private Task<DateTime> ChangedAtAsync(Guid businessId) => ScalarAsync<DateTime>(
        "SELECT management_changed_at FROM provider.businesses WHERE id = @id", businessId);

    /// <summary>"verified management [available]" of the branch in search.</summary>
    private Task<string> SearchStateAsync(Guid branchId) => ScalarAsync<string>("""
        SELECT concat_ws(' ', document.is_verified_provider::text, document.management_status,
                         CASE WHEN row.live_available_until IS NOT NULL THEN 'available' END)
        FROM search.search_documents document
        JOIN search.branch_availability row ON row.branch_id = document.id WHERE document.id = @id
        """, branchId);
}
