using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice b0 (API-40.1, API-40.4 GET; design §17.2, §21.2; security review ST-053 S-12, S-14, S-16, S-19, S-23):
/// who lists and reads a business, and what each of them reads.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BusinessProfileReadTests(PostgresFixture database) : BusinessProfileTestBase(database)
{
    [Fact]
    public async Task The_list_holds_each_business_a_caller_has_a_role_on_with_its_roles()
    {
        // API-40.1: any ACTIVE role, one row a business with every role on it; a revoked role is gone at once (S-16).
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var manager = await host.SignInAsUserAsync();
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", ready.BusinessId.ToString(), ready.BranchId);
        await GrantAsync(manager.UserId, "CATALOG_EDITOR", ready.BusinessId.ToString(), ready.BranchId);
        var draftId = Guid.Parse(await host.CreateDraftAsync(manager.Token, "Zeta Repairs"));
        // UX review U23: the Kannada dashboard names a business by its Kannada name.
        await ExecuteAsync("UPDATE provider.businesses SET display_name_kn = 'ಆಶಾ ಸ್ಟೋರ್ಸ್' WHERE id = @id",
            ready.BusinessId);

        var owners = await ListAsync(host, ready.Owner.Token);
        var managers = await ListAsync(host, manager.Token);
        await ExecuteAsync("UPDATE identity.role_assignments SET status = 'REVOKED' WHERE business_id = @id",
            ready.BusinessId);
        var afterRevoke = await ListAsync(host, manager.Token);

        var owned = Assert.Single(owners);
        Assert.Equal((ready.BusinessId, "ACTIVE", 1), (owned.GetProperty("id").GetGuid(),
            owned.GetProperty("operationalStatus").GetString(), owned.GetProperty("branchCount").GetInt32()));
        Assert.Equal(["OWNER"], Strings(owned.GetProperty("roles")));
        Assert.Equal("ಆಶಾ ಸ್ಟೋರ್ಸ್", owned.GetProperty("nameKn").GetString());
        Assert.Equal(JsonValueKind.Null, managers[1].GetProperty("nameKn").ValueKind);
        Assert.Equal([ready.BusinessId, draftId], managers.Select(item => item.GetProperty("id").GetGuid()));
        Assert.Equal(["BRANCH_MANAGER", "CATALOG_EDITOR"], Strings(managers[0].GetProperty("roles")));
        Assert.Equal(["DRAFT_CREATOR"], Strings(managers[1].GetProperty("roles")));
        Assert.Equal([draftId], afterRevoke.Select(item => item.GetProperty("id").GetGuid()));
    }

    [Fact]
    public async Task A_creator_s_draft_that_someone_owns_is_not_listed_for_the_creator()
    {
        // Architect §18 F1 (hook review of c5ce6afc): the list follows ProviderScope's creator rule, "nobody owns it".
        await using var host = Host();
        var creator = await host.SignInAsUserAsync();
        var draftId = await host.CreateDraftAsync(creator.Token, "Asha Stores");
        var owner = await host.SignInAsUserAsync();
        await GrantAsync(owner.UserId, "OWNER", draftId, null);

        Assert.Empty(await ListAsync(host, creator.Token));
        Assert.Equal(["OWNER"], Strings(Assert.Single(await ListAsync(host, owner.Token)).GetProperty("roles")));
    }

    [Fact]
    public async Task The_list_stops_at_fifty_businesses_by_name()
    {
        // Architect §18 F5 (CS-42): 51 open drafts, copied from one, list the first 50 by name.
        await using var host = Host();
        var creator = await host.SignInAsUserAsync();
        var firstId = Guid.Parse(await host.CreateDraftAsync(creator.Token, "Asha Stores 00"));
        await ExecuteAsync("""
            INSERT INTO provider.businesses (id, display_name, slug, source, primary_category_id, created_by)
            SELECT gen_random_uuid(), 'Asha Stores ' || lpad(number::text, 2, '0'),
                   slug || '-' || number, source, primary_category_id, created_by
            FROM provider.businesses, generate_series(1, 50) AS number WHERE id = @id
            """, firstId);

        var listed = await ListAsync(host, creator.Token);

        Assert.Equal(Enumerable.Range(0, 50).Select(number => $"Asha Stores {number:00}"),
            listed.Select(item => item.GetProperty("name").GetString()));
    }

    [Fact]
    public async Task Only_the_owner_reads_the_legal_name_a_waiting_rename_and_its_permission()
    {
        // S-12, S-14, S-19: branch staff read the business without the owner's fields.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await ExecuteAsync("UPDATE provider.businesses SET legal_name = 'Meera S' WHERE id = @id", ready.BusinessId);
        await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId, new { displayName = "Meera Tailors" });
        var manager = await host.SignInAsUserAsync();
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", ready.BusinessId.ToString(), ready.BranchId);

        var owners = await OkAsync(await host.SendAsync(HttpMethod.Get, BusinessPath(ready.BusinessId),
            ready.Owner.Token));
        var managers = await OkAsync(await host.SendAsync(HttpMethod.Get, BusinessPath(ready.BusinessId),
            manager.Token));

        Assert.Equal(("Meera S", "Meera Tailors"), (owners.GetProperty("legalName").GetString(),
            owners.GetProperty("pendingName").GetProperty("displayName").GetString()));
        Assert.Equal(["business.profile.edit"], Strings(owners.GetProperty("permissions")));
        Assert.Equal(["OWNER"], Strings(owners.GetProperty("roles")));
        Assert.False(managers.TryGetProperty("legalName", out _));
        Assert.False(managers.TryGetProperty("pendingName", out _));
        Assert.Empty(Strings(managers.GetProperty("permissions")));
        Assert.Equal(["BRANCH_MANAGER"], Strings(managers.GetProperty("roles")));
    }

    [Fact]
    public async Task A_closed_business_reads_with_its_reason_and_reopening_date_and_its_branch_count()
    {
        // Design §17.2: the GET gives the close sheet what it shows (0057's columns); UX review U13: the sheet counts
        // the published branches, the ones customers can see, and neither count holds an archived branch.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await ExecuteAsync("""
            UPDATE provider.businesses SET operational_status = 'TEMPORARILY_CLOSED',
              operational_reason_code = 'RENOVATION', reopens_on = DATE '2027-01-15'
            WHERE id = @id
            """, ready.BusinessId);

        var business = await ReadBusinessAsync();
        await ExecuteAsync("UPDATE provider.branches SET status = 'PUBLISHED' WHERE id = @id", ready.BranchId);
        var published = await ReadBusinessAsync();
        await ExecuteAsync("UPDATE provider.branches SET archived_at = now() WHERE id = @id", ready.BranchId);
        var archived = await ReadBusinessAsync();

        Assert.Equal(("TEMPORARILY_CLOSED", "RENOVATION", "2027-01-15", 1),
            (business.GetProperty("operationalStatus").GetString(),
                business.GetProperty("operationalReasonCode").GetString(),
                business.GetProperty("reopensOn").GetString(), business.GetProperty("branchCount").GetInt32()));
        Assert.Equal([0, 1, 0], new[] { business, published, archived }
            .Select(read => read.GetProperty("publishedBranchCount").GetInt32()));
        Assert.Equal(0, archived.GetProperty("branchCount").GetInt32());

        async Task<JsonElement> ReadBusinessAsync() => await OkAsync(await host.SendAsync(HttpMethod.Get,
            BusinessPath(ready.BusinessId), ready.Owner.Token));
    }

    [Fact]
    public async Task A_catalog_editor_reads_without_permissions_and_cannot_change_the_business()
    {
        // Security S-14, S-23: a catalog editor, like a branch manager, reads the business and holds no business
        // permission; a draft's creator holds business.profile.edit.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var editor = await host.SignInAsUserAsync();
        await GrantAsync(editor.UserId, "CATALOG_EDITOR", ready.BusinessId.ToString(), ready.BranchId);
        var creator = await host.SignInAsync();
        var draftId = Guid.Parse(await host.CreateDraftAsync(creator, "Asha Stores"));

        var editors = await OkAsync(await host.SendAsync(HttpMethod.Get, BusinessPath(ready.BusinessId),
            editor.Token));
        var change = await PatchAsync(host, editor.Token, ready.BusinessId,
            await BusinessVersionAsync(ready.BusinessId), new { description = "Mine" });
        var creators = await OkAsync(await host.SendAsync(HttpMethod.Get, BusinessPath(draftId), creator));

        Assert.Empty(Strings(editors.GetProperty("permissions")));
        Assert.False(editors.TryGetProperty("legalName", out _));
        await AssertNotFoundAsync(change, "No such business.");
        Assert.Equal(["business.profile.edit"], Strings(creators.GetProperty("permissions")));
    }

    [Fact]
    public async Task An_archived_business_is_gone_for_its_owner()
    {
        // Security S-23: an archived business is 404 on GET and PATCH and is not listed.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var version = await BusinessVersionAsync(ready.BusinessId);
        await ExecuteAsync("UPDATE provider.businesses SET archived_at = now() WHERE id = @id", ready.BusinessId);

        await AssertNotFoundAsync(await host.SendAsync(HttpMethod.Get, BusinessPath(ready.BusinessId),
            ready.Owner.Token), "No such business.");
        await AssertNotFoundAsync(await PatchAsync(host, ready.Owner.Token, ready.BusinessId, version + 1,
            new { description = "Back" }), "No such business.");
        Assert.Empty(await ListAsync(host, ready.Owner.Token));
    }

    [Fact]
    public async Task Nobody_without_a_role_reads_or_changes_the_business()
    {
        // API-04.2, DEC-054 item 7: another owner, a customer, and the creator once the business is verified, 404.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var otherOwner = await host.SignInAsUserAsync();
        await GrantAsync(otherOwner.UserId, "OWNER", await host.CreateDraftAsync(otherOwner.Token, "Ravi Plumbing"),
            null);
        var version = await BusinessVersionAsync(ready.BusinessId);

        foreach (var token in new[] { otherOwner.Token, await host.SignInAsync(), ready.Creator })
        {
            await AssertNotFoundAsync(await host.SendAsync(HttpMethod.Get, BusinessPath(ready.BusinessId), token),
                "No such business.");
            await AssertNotFoundAsync(await PatchAsync(host, token, ready.BusinessId, version,
                new { description = "Ours" }), "No such business.");
            Assert.DoesNotContain(await ListAsync(host, token),
                item => item.GetProperty("id").GetGuid() == ready.BusinessId);
        }
        Assert.Equal(version, await BusinessVersionAsync(ready.BusinessId));
    }
}
