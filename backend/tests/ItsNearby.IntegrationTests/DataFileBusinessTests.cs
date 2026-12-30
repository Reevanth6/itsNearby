using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-115 (design §4; security review S-4; DEC-092): whose business is in whose file. An owner's, whole; a draft nobody
/// verified, in its creator's; of any other they once added, the name. Never the other people who run it.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class DataFileBusinessTests(PostgresFixture database) : DataFileTestBase(database)
{
    [Fact]
    public async Task An_owner_s_file_has_the_business_its_numbers_its_private_address_and_its_offers()
    {
        await using var host = Host();
        var shop = await ManagedBranchAsync(host, Home(12.9351, 77.6243));
        await FillAsync(shop.BusinessId, shop.BranchId, shop.Owner.UserId);
        await CreatedOfferAsync(host, shop.Owner.Token, await FanAsync(shop.BranchId));

        var file = await FileAsync(host, shop.Owner.UserId);

        var inFile = Only(file.GetProperty("businesses").GetProperty("yours"));
        var business = inFile.GetProperty("business");
        Assert.Equal(("Meera Tailoring Works", "Ravi Kumar Traders", "Ravi and Sons", "Ravi Home Repairs"),
            (Text(business, "name"), Text(business, "legalName"), Text(business, "previousName"),
                Text(business, "waitingName")));
        Assert.Equal(("https://new.example.in", "https://ravi.example.in", "https://old.example.in"),
            (Text(business, "website"), Text(business, "websiteCustomersSee"), Text(business, "previousWebsite")));
        var branch = Only(inFile.GetProperty("branches"));
        Assert.Equal(("Ravi Plumbing", "Koramangala", "BUSY", "At a customer in Jayanagar"),
            (Text(branch.GetProperty("branch"), "name"), Text(branch.GetProperty("branch"), "area"),
                Text(branch.GetProperty("branch"), "liveStatus"), Text(branch.GetProperty("branch"), "liveNote")));
        var address = branch.GetProperty("privateAddress");
        Assert.Equal(("4, 2nd Cross", "560034", 12.9351), (Text(address, "line1"), Text(address, "pincode"),
            address.GetProperty("lat").GetDouble()));
        var contact = Only(branch.GetProperty("contacts"));
        Assert.Equal((OwnersNumber, false), (Text(contact, "value"), contact.GetProperty("isPublic").GetBoolean()));
        Assert.Equal(EarlierNumber, Only(Only(branch.GetProperty("earlierPhones")).GetProperty("phones")).GetString());
        Assert.Equal(("2026-12-30", "Closed for my daughter's wedding"),
            (Text(Only(branch.GetProperty("specialDays")), "dateFrom"),
                Text(Only(branch.GetProperty("specialDays")), "note")));
        var offer = Only(file.GetProperty("offers"));
        Assert.Equal(("Havells ceiling fan", 2499m, "IN_STOCK", shop.BusinessId),
            (Text(offer, "name"), offer.GetProperty("priceAmount").GetDecimal(), Text(offer, "stockStatus"),
                offer.GetProperty("businessId").GetGuid()));
        Assert.Equal((JsonValueKind.Object, JsonValueKind.Array),
            (offer.GetProperty("details").ValueKind, offer.GetProperty("batches").ValueKind));
        Assert.Empty(file.GetProperty("shortened").EnumerateArray());
    }

    [Fact]
    public async Task Each_branch_has_its_own_private_address_or_none()
    {
        await using var host = Host();
        var (shop, sibling) = await ManagedPairAsync(host);
        await ExecuteAsync("DELETE FROM provider.branch_private_addresses WHERE branch_id = @sibling", new { sibling });

        var file = await FileAsync(host, shop.Owner.UserId);

        var branches = Only(file.GetProperty("businesses").GetProperty("yours")).GetProperty("branches")
            .EnumerateArray().ToDictionary(branch => branch.GetProperty("branch").GetProperty("id").GetGuid(),
                branch => branch.GetProperty("privateAddress").ValueKind);
        Assert.Equal((JsonValueKind.Object, JsonValueKind.Null), (branches[shop.BranchId], branches[sibling]));
    }

    [Fact]
    public async Task Two_owners_each_get_the_business_and_neither_is_told_of_the_other()
    {
        await using var host = Host();
        var shop = await ManagedBranchAsync(host);
        var partner = await host.SignInAsUserAsync();
        await GrantAsync(partner.UserId, "OWNER", shop.BusinessIdText, null);
        await FillAsync(shop.BusinessId, shop.BranchId, partner.UserId);

        var owners = await FileTextAsync(host, shop.Owner.UserId);
        var partners = await FileTextAsync(host, partner.UserId);

        Assert.All([owners, partners], text => Assert.Contains(OwnersNumber, text));
        Assert.DoesNotContain(partner.UserId.ToString(), owners);
        Assert.DoesNotContain(shop.Owner.UserId.ToString(), partners);
        Assert.DoesNotContain(shop.Creator.UserId.ToString(), owners);
    }

    [Fact]
    public async Task Someone_who_only_once_added_it_gets_its_name()
    {
        await using var host = Host();
        var shop = await ManagedBranchAsync(host);
        await FillAsync(shop.BusinessId, shop.BranchId, shop.Owner.UserId);
        await CreatedOfferAsync(host, shop.Owner.Token, await FanAsync(shop.BranchId));

        var text = await FileTextAsync(host, shop.Creator.UserId);

        var businesses = JsonDocument.Parse(text).RootElement.GetProperty("businesses");
        Assert.Empty(businesses.GetProperty("yours").EnumerateArray());
        Assert.Equal("Meera Tailoring Works", Text(Only(businesses.GetProperty("onceAdded")), "name"));
        Assert.All([OwnersNumber, EarlierNumber, "2nd Cross", "Ravi Kumar Traders", "wedding", "Havells"],
            held => Assert.DoesNotContain(held, text));
    }

    [Theory]
    [InlineData("DRAFT", "UNVERIFIED", true)]
    [InlineData("ARCHIVED", "REJECTED", true)] // their own number and address stay in it until the account goes
    [InlineData("ARCHIVED", "REVOKED", false)] // it was verified once, for someone
    [InlineData("PUBLISHED", "UNVERIFIED", false)]
    public async Task A_draft_nobody_verified_is_its_creator_s(string publication, string verification, bool isTheirs)
    {
        await using var host = Host();
        var draft = await DraftBranchAsync(host);
        await FillAsync(draft.BusinessId, draft.BranchId, draft.Creator.UserId);
        await ExecuteAsync("""
            UPDATE provider.businesses SET publication_status = @publication, verification_status = @verification
            WHERE id = @BusinessId
            """, new { publication, verification, draft.BusinessId });

        var text = await FileTextAsync(host, draft.Creator.UserId);
        var once = JsonDocument.Parse(text).RootElement.GetProperty("businesses").GetProperty("onceAdded");
        await ExecuteAsync("UPDATE provider.businesses SET publication_status = 'ARCHIVED' WHERE id = @BusinessId",
            new { draft.BusinessId });

        Assert.Equal((isTheirs, isTheirs), (text.Contains(OwnersNumber), text.Contains("2nd Cross")));
        Assert.Equal(isTheirs ? 0 : 1, once.GetArrayLength()); // in one place or the other
    }

    [Fact]
    public async Task A_draft_someone_else_owns_or_a_listing_we_seeded_is_not_its_creator_s()
    {
        await using var host = Host();
        var owned = await DraftBranchAsync(host);
        await FillAsync(owned.BusinessId, owned.BranchId, owned.Creator.UserId);
        await GrantAsync((await host.SignInAsUserAsync()).UserId, "OWNER", owned.BusinessIdText, null);
        var seeded = await DraftBranchAsync(host);
        await FillAsync(seeded.BusinessId, seeded.BranchId, seeded.Creator.UserId);
        await ExecuteAsync("UPDATE provider.businesses SET source = 'ADMIN_SEEDED' WHERE id = @BusinessId",
            new { seeded.BusinessId });

        var texts = new[]
        {
            await FileTextAsync(host, owned.Creator.UserId), await FileTextAsync(host, seeded.Creator.UserId)
        };

        Assert.All(texts, text => Assert.DoesNotContain(OwnersNumber, text));
        Assert.All(texts, text => Assert.Contains("Meera Tailoring Works", text));
    }

    [Theory]
    [InlineData(500, 0, false)]
    [InlineData(501, 0, true)]
    [InlineData(0, 500, false)]
    [InlineData(0, 501, true)]
    public async Task More_businesses_than_one_file_reads_are_said_to_be_cut(int roles, int drafts, bool isCut)
    {
        await using var host = Host();
        var person = await host.SignInAsUserAsync();
        await ExecuteAsync("""
            INSERT INTO identity.role_assignments (id, user_id, role, business_id)
            SELECT gen_random_uuid(), @UserId, 'OWNER', gen_random_uuid() FROM generate_series(1, @roles);
            INSERT INTO provider.businesses (id, display_name, slug, source, primary_category_id, created_by)
            SELECT gen_random_uuid(), 'Draft ' || number, 'cut-' || gen_random_uuid(), 'FIRST_PARTY', gen_random_uuid(),
                   @UserId
            FROM generate_series(1, @drafts) number;
            """, new { person.UserId, roles, drafts });

        try
        {
            var file = await FileAsync(host, person.UserId);

            Assert.Equal(isCut ? ["businesses"] : [],
                file.GetProperty("shortened").EnumerateArray().Select(name => name.GetString()));
        }
        finally
        {
            await ExecuteAsync("""
                DELETE FROM provider.businesses WHERE created_by = @UserId;
                DELETE FROM identity.role_assignments WHERE user_id = @UserId;
                """, new { person.UserId });
        }
    }

    [Fact]
    public async Task A_branch_manager_s_file_has_the_role_and_nothing_of_the_business()
    {
        await using var host = Host();
        var shop = await ManagedBranchAsync(host);
        await FillAsync(shop.BusinessId, shop.BranchId, shop.Owner.UserId);
        var manager = await host.SignInAsUserAsync();
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", shop.BusinessIdText, shop.BranchId);

        var text = await FileTextAsync(host, manager.UserId);

        var role = Only(JsonDocument.Parse(text).RootElement.GetProperty("account").GetProperty("roles"));
        Assert.Equal(("BRANCH_MANAGER", shop.BranchId), (Text(role, "role"), role.GetProperty("branchId").GetGuid()));
        Assert.DoesNotContain("2nd Cross", text); // LOC-05: the private address is the owner's alone
        Assert.DoesNotContain(OwnersNumber, text);
        Assert.DoesNotContain("Meera Tailoring Works", text);
    }
}
