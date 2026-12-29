using System.Net;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-121 (design §6, §7; DEC-107 item 7): a business's website when its last owner deletes their account, and when
/// somebody claims the business again. <see cref="OwnerDataScrubTests"/> has the columns.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OwnerlessWebsiteTests(PostgresFixture database) : OwnerlessBusinessTestBase(database)
{
    private const string Link = "https://meera.example.in/";
    private static readonly object ClaimApproved = new { decision = "APPROVE", reasonCode = "DOCUMENTS_VERIFIED" };

    [Fact]
    public async Task Customers_no_longer_get_it_and_only_a_waiting_one_is_recorded_as_dropped()
    {
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        await SetWebsiteAsync(shop.BusinessId, approved: Link);
        var before = await PublicProfileAsync(host, shop.BranchId);

        await LeaveAsync(shop.Owner.UserId);

        var after = await PublicProfileAsync(host, shop.BranchId);
        Assert.Equal((true, false), (before.GetProperty("hasWebsite").GetBoolean(),
            after.GetProperty("hasWebsite").GetBoolean()));
        Assert.DoesNotContain(await TestAudit.RowsAboutAsync(Database.DataSource, shop.BusinessId.ToString()),
            row => row.StartsWith("BUSINESS_WEBSITE_DROPPED", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_approval_and_the_last_owner_s_leaving_at_once_leave_no_website(bool approvalLandsFirst)
    {
        // CS-48: whichever comes first, the link is gone afterwards.
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        await SetWebsiteAsync(shop.BusinessId, approved: null);
        var moderator = await new VerificationSteps(host, Database).StaffAsync();
        var item = await ProviderApiTestHost.JsonAsync(await host.SendAsync(HttpMethod.Get,
            $"/v1/admin/business-websites/{shop.BusinessId}", moderator.Token));
        var closed = await CloseAccountAsync(shop.Owner.UserId);
        Task<HttpResponseMessage> ApproveAsync() => host.SendAsync(HttpMethod.Post,
            $"/v1/admin/business-websites/{shop.BusinessId}/decision", moderator.Token, new
            {
                decision = "APPROVE", reasonCode = "OWN_WEBSITE", website = Link,
                requestedAt = item.GetProperty("requestedAt").GetDateTimeOffset()
            }, new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await BusinessProfileTestBase.LockBusinessAsync(holder, holding, shop.BusinessId);

        Task<HttpResponseMessage>? approval = approvalLandsFirst ? ApproveAsync() : null;
        if (approval is not null)
            Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 1));
        var leaving = DeliverAsync(Consumer(), closed);
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID,
            approvalLandsFirst ? 2 : 1));
        approval ??= ApproveAsync();
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 2));
        await holding.CommitAsync();
        await leaving;

        Assert.Equal(approvalLandsFirst ? HttpStatusCode.OK : HttpStatusCode.NotFound, (await approval).StatusCode);
        Assert.Equal(0, await ScalarAsync<int>("""
            SELECT num_nonnulls(website_url, approved_website_url, previous_website_url) FROM provider.businesses
            WHERE id = @id
            """, shop.BusinessId));
    }

    [Fact]
    public async Task A_link_from_before_the_claim_doesn_t_wait_for_the_next_owner()
    {
        // A shop that lost its owner before this story still holds the link they asked for (BUG-032).
        await EvidenceFiles.DeleteAllAsync(Database);
        await using var host = Host();
        var steps = new VerificationSteps(host, Database);
        var shop = await ManagedShopAsync(host);
        await LeaveAsync(shop.Owner.UserId);
        await SetWebsiteAsync(shop.BusinessId, approved: null);
        var claim = await steps.SubmittedClaimOnAsync(shop.BusinessId, "RECLAIM_UNMANAGED", withPhoneMatch: true);
        var admin = await steps.AdminAsync();
        host.Auth.Clock.Advance(TimeSpan.FromMinutes(2));

        var approved = await steps.DecideAsync(admin.Token, claim, ClaimApproved);

        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        Assert.Equal("VERIFIED 0", await ScalarAsync<string>("""
            SELECT verification_status || ' ' || num_nonnulls(website_url, website_asked_at, website_asked_by)
            FROM provider.businesses WHERE id = @id
            """, shop.BusinessId));
        await EvidenceFiles.DeleteAllAsync(Database);
    }

    [Fact]
    public async Task A_first_approval_keeps_the_link_its_owner_asked_for()
    {
        // DEC-107 item 4: it waits from now on.
        await EvidenceFiles.DeleteAllAsync(Database);
        await using var host = Host();
        var steps = new VerificationSteps(host, Database);
        var claim = await steps.SubmittedDraftClaimAsync("Meera Boutique");
        var businessId = await steps.ScalarAsync<Guid>("SELECT business_id FROM provider.claims WHERE id = @ClaimId",
            claim);
        await SetWebsiteAsync(businessId, approved: null);
        var admin = await steps.AdminAsync();

        var approved = await steps.DecideAsync(admin.Token, claim, ClaimApproved);

        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);
        var item = await host.SendAsync(HttpMethod.Get, $"/v1/admin/business-websites/{businessId}", admin.Token);
        Assert.Equal(Link, (await ProviderApiTestHost.JsonAsync(item)).GetProperty("pending").GetProperty("url")
            .GetString());
        await ExecuteAsync("UPDATE provider.businesses SET archived_at = now() WHERE id = @id", businessId);
        await EvidenceFiles.DeleteAllAsync(Database);
    }

    /// <summary>The link the owner asked for, and the one customers get, or null while it waits.</summary>
    private Task SetWebsiteAsync(Guid businessId, string? approved) => ExecuteAsync($"""
        UPDATE provider.businesses
        SET website_url = '{Link}', approved_website_url = {(approved is null ? "NULL" : $"'{approved}'")},
            website_asked_at = {(approved is null ? "now(), website_asked_by = gen_random_uuid()" : "NULL")}
        WHERE id = @id
        """, businessId);
}
