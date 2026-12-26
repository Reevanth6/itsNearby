using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-115 (V2-LIF-01.2, design §3.2; A-4, S-8): what the page says will happen to each of a person's shops is what the
/// deletion then does.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AccountClosurePreviewTests(PostgresFixture database) : OwnerlessBusinessTestBase(database)
{
    [Fact]
    public async Task A_published_shop_stays_unmanaged()
    {
        await using var host = Host();
        var shop = await ManagedShopAsync(host);

        var said = Assert.Single(await SaidAsync(host, shop.Owner.Token));
        await LeaveAsync(shop.Owner.UserId);

        Assert.Equal((shop.BusinessId, "STAYS_UNMANAGED", true), said);
        Assert.Equal("REVOKED UNMANAGED PUBLISHED ACTIVE", await StateAsync(shop.BusinessId));
    }

    [Fact]
    public async Task A_shop_run_from_home_stays_too_and_says_it_has_no_public_place()
    {
        // DEC-089 item 3: the page adds that its name and area stay.
        await using var host = Host();
        var home = await PublishedBranchAsync(host);
        await ManageAsync(home.BusinessId);

        var said = Assert.Single(await SaidAsync(host, home.Owner.Token));

        Assert.Equal((home.BusinessId, "STAYS_UNMANAGED", false), said);
    }

    [Fact]
    public async Task A_shop_with_another_owner_stays_with_them()
    {
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        var partner = await host.SignInAsUserAsync();
        await GrantAsync(partner.UserId, "OWNER", shop.BusinessId.ToString(), null);

        var said = Assert.Single(await SaidAsync(host, shop.Owner.Token));
        await LeaveAsync(shop.Owner.UserId);
        var toThePartner = Assert.Single(await SaidAsync(host, partner.Token));

        Assert.Equal((shop.BusinessId, "STAYS_WITH_CO_OWNER", true), said);
        Assert.Equal("VERIFIED MANAGED PUBLISHED ACTIVE", await StateAsync(shop.BusinessId));
        Assert.Equal("STAYS_UNMANAGED", toThePartner.Outcome); // the last one now
    }

    [Fact]
    public async Task A_suspended_shop_stays_suspended()
    {
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        await ExecuteAsync("""
            UPDATE provider.businesses
            SET operational_status = 'SUSPENDED', suspended_from_status = 'ACTIVE', suspension_reason = 'FRAUD'
            WHERE id = @id
            """, shop.BusinessId);

        var said = Assert.Single(await SaidAsync(host, shop.Owner.Token));
        await LeaveAsync(shop.Owner.UserId);

        Assert.Equal("STAYS_SUSPENDED", said.Outcome);
        Assert.Equal("REVOKED UNMANAGED PUBLISHED SUSPENDED", await StateAsync(shop.BusinessId));
    }

    [Fact]
    public async Task A_shop_that_was_never_published_and_an_unfinished_one_are_removed()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await ManageAsync(ready.BusinessId);
        var draft = Guid.Parse(await host.CreateDraftAsync(ready.Owner.Token));

        var said = await SaidAsync(host, ready.Owner.Token);
        await LeaveAsync(ready.Owner.UserId);

        Assert.Equal([(draft, "REMOVED"), (ready.BusinessId, "REMOVED")],
            said.Select(business => (business.Id, business.Outcome)).OrderBy(business => business.Id == draft ? 0 : 1));
        Assert.StartsWith("REVOKED UNMANAGED ARCHIVED", await StateAsync(ready.BusinessId));
        Assert.Contains("ARCHIVED", await StateAsync(draft));
    }

    [Fact]
    public async Task Only_what_the_person_owns_or_drafts_is_named()
    {
        // Not a shop they once created and someone else owns now, nor one they only manage (S-4).
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        var manager = await host.SignInAsUserAsync();
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", shop.BusinessId.ToString(), shop.BranchId);

        // A draft that became someone else's, and a listing that is public without an owner, aren't the creator's
        // either: the deletion leaves both alone (ProviderScope's creator rule).
        var ready = await ReadyBranchAsync(host);
        var listed = await host.SignInAsUserAsync();
        await ExecuteAsync("UPDATE provider.businesses SET publication_status = 'PUBLISHED' WHERE id = @id",
            Guid.Parse(await host.CreateDraftAsync(listed.Token)));

        Assert.Empty(await SaidAsync(host, shop.Creator));
        Assert.Empty(await SaidAsync(host, ready.Creator));
        Assert.Empty(await SaidAsync(host, listed.Token));
        Assert.Empty(await SaidAsync(host, manager.Token));
    }

    [Fact]
    public async Task The_request_names_the_shops_that_lose_their_owner_and_isnt_refused()
    {
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        var partner = await host.SignInAsUserAsync();
        await GrantAsync(partner.UserId, "OWNER", shop.BusinessId.ToString(), null);

        var withPartner = await BlockersAsync(host, partner);
        await ExecuteAsync("UPDATE identity.role_assignments SET status = 'REVOKED' WHERE user_id = @id",
            partner.UserId);
        var alone = await BlockersAsync(host, shop.Owner);

        Assert.Empty(withPartner); // the shop stays with its other owner
        var blocker = Assert.Single(alone);
        Assert.Equal(("SOLE_OWNER", shop.BusinessId, "STAYS_UNMANAGED"), (blocker.GetProperty("code").GetString(),
            blocker.GetProperty("businessId").GetGuid(), blocker.GetProperty("outcome").GetString()));
    }

    [Fact]
    public async Task A_signed_out_session_reads_nothing()
    {
        await using var host = Host();
        var user = await host.SignInAsUserAsync();
        await host.Auth.LogoutAsync(user.Token, null);

        foreach (var path in new[] { "/v1/me/account-closure", "/v1/me/deletion-requests" })
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await host.SendAsync(HttpMethod.Get, path, user.Token)).StatusCode);
    }

    private async Task<List<JsonElement>> BlockersAsync(ProviderApiTestHost host, SignedInProvider person)
    {
        var phone = await ScalarAsync<string>("SELECT phone_e164 FROM identity.users WHERE id = @id", person.UserId);
        var grant = await host.Auth.GrantStepUpAsync(phone, person.Token, "ACCOUNT_DELETION");
        var response = await host.SendAsync(HttpMethod.Post, "/v1/me/deletion-requests", person.Token,
            new { kind = "ACCOUNT_DELETION" }, new Dictionary<string, string>
            {
                ["Idempotency-Key"] = Guid.CreateVersion7().ToString(), ["X-Step-Up-Token"] = grant
            });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await ProviderApiTestHost.JsonAsync(response)).GetProperty("blockers").EnumerateArray().ToList();
    }

    private Task ManageAsync(Guid businessId) =>
        ExecuteAsync("UPDATE provider.businesses SET management_status = 'MANAGED' WHERE id = @id", businessId);

    private static async Task<List<(Guid Id, string? Outcome, bool HasPublicPlace)>> SaidAsync(
        ProviderApiTestHost host, string token)
    {
        var response = await host.SendAsync(HttpMethod.Get, "/v1/me/account-closure", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        return (await ProviderApiTestHost.JsonAsync(response)).GetProperty("businesses").EnumerateArray()
            .Select(business =>
            {
                Assert.Equal(["hasPublicPlace", "id", "name", "outcome"],
                    business.EnumerateObject().Select(field => field.Name).Order());
                return (business.GetProperty("id").GetGuid(), business.GetProperty("outcome").GetString(),
                    business.GetProperty("hasPublicPlace").GetBoolean());
            }).ToList();
    }
}
