using System.Net;
using Dapper;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-032 (AC-ID-05.a; design §4, security review S-1 to S-4): nothing of a deleted owner is left on their business
/// for staff to publish or the next owner to read, and a draft they leave behind keeps no number or home address.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OwnerDataScrubTests(PostgresFixture database) : OwnerlessBusinessTestBase(database)
{
    private const string NewNumber = "+918041239876";

    [Fact]
    public async Task Nothing_of_the_owner_is_left_on_the_shop()
    {
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        var oldNumber = AuthTestHost.NewPhone();
        // Three numbers over time, so the history holds the first two; then a move that waits for staff.
        foreach (var number in new[] { oldNumber, NewNumber })
            await PutOkAsync(host, shop.Owner.Token, await ReadAsync(host, shop.Owner.Token, shop.BranchId),
                "contacts", PhoneContacts(number));
        Assert.Equal(HttpStatusCode.OK, (await MoveFarAsync(host, shop)).StatusCode);
        var home = (await CreatedAsync(await host.PostAsync(Branches, shop.Owner.Token,
            ServiceArea(shop.BusinessId.ToString(), Home())))).GetProperty("id").GetGuid();
        Geocoder.Answer = AtTheShop;
        var unopened = (await CreatedAsync(await host.PostAsync(Branches, shop.Owner.Token,
            Storefront(shop.BusinessId.ToString(), Gps(AtTheShop), "Unopened shop")))).GetProperty("id").GetGuid();
        await SetOwnerFactsAsync(shop);

        await LeaveAsync(shop.Owner.UserId);

        await using var connection = await Database.DataSource.OpenConnectionAsync();
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>("""
            SELECT num_nonnulls(legal_name, previous_display_name, previous_display_name_kn, previous_name_replaced_at,
              pending_display_name, pending_display_name_kn, name_review_since, name_review_requested_by,
              website_url, approved_website_url, website_asked_at, website_asked_by, previous_website_url,
              previous_website_ended_at)
            FROM provider.businesses WHERE id = @BusinessId
            """, new { shop.BusinessId }));
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>("""
            SELECT sum(num_nonnulls(location_review_reason, location_review_since, contact_review_reason,
              contact_review_since, pending_public_point, pending_public_address_text, pending_location_source,
              pending_location_accuracy_m, pending_locality_id, pending_pincode))::int
            FROM provider.branches WHERE business_id = @BusinessId
            """, new { shop.BusinessId }));
        Assert.Equal("0 0 0 0", await connection.ExecuteScalarAsync<string>("""
            WITH shops AS (SELECT id FROM provider.branches WHERE business_id = @BusinessId)
            SELECT concat_ws(' ',
              (SELECT count(*) FROM provider.branch_contacts WHERE branch_id IN (SELECT id FROM shops)),
              (SELECT count(*) FROM provider.branch_private_addresses WHERE branch_id IN (SELECT id FROM shops)),
              (SELECT count(*) FROM provider.branch_live_status WHERE branch_id IN (SELECT id FROM shops)),
              (SELECT count(note) FROM provider.branch_special_hours WHERE branch_id IN (SELECT id FROM shops)))
            """, new { shop.BusinessId }));
        // The public shop keeps its address; the two branches nobody ever saw are archived without theirs.
        Assert.Equal(["PUBLISHED true", "ARCHIVED false", "ARCHIVED false"], await connection.QueryAsync<string>("""
            SELECT status || ' ' || (public_point IS NOT NULL AND public_address_text IS NOT NULL)
            FROM provider.branches WHERE id = ANY(@ids) ORDER BY array_position(@ids, id)
            """, new { ids = new[] { shop.BranchId, home, unopened } }));
        Assert.Equal(["UNMANAGED"], await connection.QueryAsync<string>("""
            SELECT cleared_reason FROM provider.live_status_history WHERE branch_id = @BranchId
            """, new { shop.BranchId }));
        // The changes are still counted (DEC-050), without their numbers.
        Assert.Equal((2, 0), await connection.QuerySingleAsync<(int, int)>("""
            SELECT count(*)::int, coalesce(sum(cardinality(previous_phones)), 0)::int
            FROM provider.branch_contact_changes WHERE branch_id = @BranchId
            """, new { shop.BranchId }));
        var recorded = await TestAudit.RowsAboutAsync(Database.DataSource, shop.BusinessId.ToString());
        Assert.Contains("BUSINESS_RENAME_DROPPED OWNERSHIP SERVICE", recorded);
        Assert.Contains("BUSINESS_WEBSITE_DROPPED OWNERSHIP SERVICE", recorded);
        Assert.Empty(await TablesHoldingAsync(oldNumber));
        Assert.Empty(await TablesHoldingAsync(NewNumber));
    }

    [Fact]
    public async Task The_drafts_an_account_leaves_keep_no_number_and_no_address()
    {
        // S-3: one archived by the deletion itself, and one the user had archived before.
        await using var host = Host();
        var creator = await host.SignInAsUserAsync();
        var branches = new List<Guid>();
        Geocoder.Answer = AtTheShop;
        foreach (var isArchivedBefore in new[] { false, true })
        {
            var businessId = await host.CreateDraftAsync(creator.Token);
            branches.Add((await CreatedAsync(await host.PostAsync(Branches, creator.Token,
                Storefront(businessId, Gps(AtTheShop))))).GetProperty("id").GetGuid());
            var branch = await CreatedAsync(await host.PostAsync(Branches, creator.Token,
                ServiceArea(businessId, Home())));
            await PutOkAsync(host, creator.Token, branch, "contacts", PhoneContacts());
            branches.Add(branch.GetProperty("id").GetGuid());
            if (isArchivedBefore)
                await ExecuteAsync("""
                    UPDATE provider.businesses SET publication_status = 'ARCHIVED', archived_at = now() WHERE id = @id
                    """, Guid.Parse(businessId));
        }

        await LeaveAsync(creator.UserId);

        foreach (var branchId in branches)
            Assert.Equal(0, await ScalarAsync<int>("""
                SELECT ((SELECT count(*) FROM provider.branch_contacts WHERE branch_id = @id)
                  + (SELECT count(*) FROM provider.branch_private_addresses WHERE branch_id = @id)
                  + num_nonnulls(public_point, public_address_text))::int
                FROM provider.branches WHERE id = @id
                """, branchId));
    }

    [Theory]
    [InlineData("UPDATE provider.branch_contact_changes SET previous_phones = '{}' WHERE branch_id = @id", true, true)]
    [InlineData("UPDATE provider.branch_contact_changes SET previous_phones = '{}' WHERE branch_id = @id", false,
        false)]
    [InlineData("UPDATE provider.branch_contact_changes SET previous_phones = ARRAY['+919876500099'] "
        + "WHERE branch_id = @id", true, false)]
    [InlineData("UPDATE provider.branch_contact_changes SET previous_phones = '{}', occurred_at = now() "
        + "WHERE branch_id = @id", true, false)]
    [InlineData("DELETE FROM provider.branch_contact_changes WHERE branch_id = @id", true, false)]
    public async Task The_phone_history_can_only_be_emptied_and_only_without_an_owner(string change, bool isOwnerless,
        bool isAllowed)
    {
        // S-4, A-5: the history stays append-only but for this, checked on the data by the trigger (0072).
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        await FlagPhonesAsync(shop.BranchId, shop.Owner.UserId);
        if (isOwnerless)
            await ExecuteAsync("UPDATE provider.businesses SET management_status = 'UNMANAGED' WHERE id = @id",
                shop.BusinessId);

        var refusal = await Record.ExceptionAsync(() => ExecuteAsync(change, shop.BranchId));

        Assert.Equal(isAllowed, refusal is null);
        if (!isAllowed) Assert.Contains("append-only", Assert.IsType<PostgresException>(refusal).MessageText);
    }

    [Theory]
    [InlineData("UPDATE provider.branches SET archived_at = now() WHERE id = @id")]
    [InlineData("""
        UPDATE provider.businesses SET archived_at = now()
        WHERE id = (SELECT business_id FROM provider.branches WHERE id = @id)
        """)]
    public async Task The_phone_history_of_an_archived_branch_or_business_can_be_emptied(string archive)
    {
        await using var host = Host();
        var shop = await ManagedShopAsync(host);
        await FlagPhonesAsync(shop.BranchId, shop.Owner.UserId);
        await ExecuteAsync(archive, shop.BranchId);

        await ExecuteAsync("UPDATE provider.branch_contact_changes SET previous_phones = '{}' WHERE branch_id = @id",
            shop.BranchId);

        Assert.Equal(0, await ScalarAsync<int>("""
            SELECT sum(cardinality(previous_phones))::int FROM provider.branch_contact_changes WHERE branch_id = @id
            """, shop.BranchId));
    }

    /// <summary>
    /// What the owner's other pages leave: a rename and a website that wait, those before, a legal name, a note, a
    /// live status.
    /// </summary>
    private async Task SetOwnerFactsAsync(ReadyBranch shop)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            UPDATE provider.businesses
            SET legal_name = 'Meera Krishnan', previous_display_name = 'Meera Stores',
                previous_display_name_kn = 'ಮೀರಾ', previous_name_replaced_at = now(),
                pending_display_name = 'Meera Krishnan Stores', pending_display_name_kn = 'ಮೀರಾ ಕೃಷ್ಣನ್',
                name_review_since = now(), name_review_requested_by = @ownerId,
                website_url = 'https://new.example.in', website_asked_at = now(), website_asked_by = @ownerId,
                approved_website_url = 'https://meera.example.in', previous_website_url = 'https://old.example.in',
                previous_website_ended_at = now()
            WHERE id = @BusinessId;
            UPDATE provider.branches
            SET contact_review_reason = 'PHONE_CHANGE_LIMIT', contact_review_since = now() WHERE id = @BranchId;
            INSERT INTO provider.branch_special_hours (id, branch_id, date_from, date_to, kind, note)
            VALUES (gen_random_uuid(), @BranchId, '2027-01-14', '2027-01-14', 'CLOSED', 'Meera is away');
            INSERT INTO provider.branch_live_status (branch_id, status, set_by, set_at, expires_at)
            VALUES (@BranchId, 'AVAILABLE', @ownerId, now(), now() + interval '2 hours');
            """, new { shop.BusinessId, shop.BranchId, ownerId = shop.Owner.UserId });
    }

    /// <summary>Every table outside Identity with a row that holds the number, in any column.</summary>
    private async Task<List<string>> TablesHoldingAsync(string number)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var tables = await connection.QueryAsync<string>("""
            SELECT quote_ident(table_schema) || '.' || quote_ident(table_name) FROM information_schema.tables
            WHERE table_type = 'BASE TABLE'
              AND table_schema IN ('provider', 'catalog', 'search', 'media', 'support', 'admin', 'platform',
                                   'engagement')
            """);
        var holding = new List<string>();
        foreach (var table in tables)
            if (await connection.ExecuteScalarAsync<bool>(
                    $"SELECT EXISTS (SELECT 1 FROM {table} AS held WHERE held::text LIKE @pattern)",
                    new { pattern = $"%{number[1..]}%" }))
                holding.Add(table);
        return holding;
    }
}
