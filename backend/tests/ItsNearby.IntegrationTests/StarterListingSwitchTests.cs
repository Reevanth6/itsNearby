using System.Net;
using Dapper;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-083 design §9.1: one switch shows or hides every starter listing, for the view and for the four readers that
/// don't use it. Nothing else is touched by it, and no row means off.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class StarterListingSwitchTests(PostgresFixture database) : StarterListingTestBase(database)
{
    private const string Name = "Tulsi Vana Bakes";

    [Theory]
    [InlineData(null)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Only_what_nobody_ever_managed_from_the_map_goes_with_the_switch(bool? isShown)
    {
        await ExecuteAsync("""
            WITH made AS (
              INSERT INTO provider.businesses (id, display_name, slug, source, publication_status, management_status,
                primary_category_id)
              SELECT gen_random_uuid(), source || ' ' || management, 'st083-' || gen_random_uuid(), source,
                     'PUBLISHED', management, @Plumbing::uuid
              FROM unnest(ARRAY['FIRST_PARTY', 'CLAIMED_FROM_THIRD_PARTY', 'ADMIN_SEEDED']) AS source,
                   unnest(ARRAY['MANAGED', 'UNMANAGED', 'NEVER_MANAGED']) AS management
              RETURNING id, display_name)
            INSERT INTO provider.branches (id, business_id, name, location_type, public_point, location_source, status)
            SELECT gen_random_uuid(), id, 'st083 ' || display_name, 'STOREFRONT',
                   ST_GeogFromText('POINT(77.6245 12.9352)'), 'OSM', 'PUBLISHED' FROM made
            """, new { ProfileSeed.Plumbing });
        if (isShown is { } shown) await SwitchAsync(shown);
        await using var connection = await Database.DataSource.OpenConnectionAsync();

        var inView = (await connection.QueryAsync<string>(
            "SELECT business_name FROM provider.v_public_branches WHERE name LIKE 'st083 %' ORDER BY 1")).ToList();
        // The condition that the other readers share says the same of every one of them.
        var byCondition = (await connection.QueryAsync<string>($"""
            SELECT business.display_name FROM provider.businesses business
            JOIN provider.branches branch ON branch.business_id = business.id
            WHERE branch.name LIKE 'st083 %' AND {StarterListings.VisibleSql} ORDER BY 1
            """)).ToList();

        Assert.Equal(inView, byCondition);
        Assert.Equal(isShown == true ? 9 : 8, inView.Count);
        Assert.Equal(isShown == true, inView.Contains("ADMIN_SEEDED NEVER_MANAGED"));
    }

    [Fact]
    public async Task A_switch_is_one_row_and_shows_only_by_a_decision()
    {
        await SwitchAsync(false);

        foreach (var (sql, constraint) in new[]
                 {
                     ("INSERT INTO provider.starter_listing_switch (is_shown, changed_at) VALUES (false, now())",
                         "starter_listing_switch_pkey"),
                     ("""
                      INSERT INTO provider.starter_listing_switch (is_only_row, is_shown, changed_at)
                      VALUES (false, false, now())
                      """, "starter_listing_switch_is_only_row_check"),
                     ("UPDATE provider.starter_listing_switch SET is_shown = true, decision = NULL",
                         "ck_starter_switch_shown_by_decision"),
                     ("UPDATE provider.starter_listing_switch SET decision = 'because'", "ck_starter_switch_decision")
                 })
        {
            var refused = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => ExecuteAsync(sql));
            Assert.Equal(constraint, refused.ConstraintName);
        }
    }

    [Fact]
    public async Task Nobody_can_open_find_or_claim_a_listing_until_it_is_switched_on()
    {
        await StoreAsync(new TestPlace(1, Name));
        var business = await BusinessOfAsync(1);
        var branch = await ScalarAsync<Guid>("SELECT id FROM provider.branches WHERE business_id = @business",
            new { business });
        await using var host = new ProviderApiTestHost(Database);
        var caller = await host.SignInAsync();

        var off = await AnswersAsync();
        await SwitchAsync(true);
        var on = await AnswersAsync();
        await SwitchAsync(false);
        var offAgain = await AnswersAsync();

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound, 0, HttpStatusCode.NotFound), off);
        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK, 1, HttpStatusCode.Created), on);
        Assert.Equal(off, offAgain);

        async Task<(HttpStatusCode Branch, HttpStatusCode Business, int Duplicates, HttpStatusCode Claim)>
            AnswersAsync()
        {
            var check = await ProviderApiTestHost.JsonAsync(await host.SendAsync(HttpMethod.Post,
                "/v1/provider/businesses/duplicate-check", caller, new { name = Name }));
            return ((await host.Auth.Client.GetAsync($"/v1/branches/{branch}")).StatusCode,
                (await host.Auth.Client.GetAsync($"/v1/businesses/{business}")).StatusCode,
                check.GetProperty("candidates").GetArrayLength(),
                (await host.ClaimAsync(caller, business.ToString(), null)).StatusCode);
        }
    }

    [Fact]
    public async Task Listings_nobody_sees_take_no_place_among_those_compared_by_address()
    {
        // One more than the comparison's limit, each more alike by name than the shop that did join.
        const string address = "80 Feet Road";
        await StoreAsync([.. Enumerable.Range(1, AddressMatches.MostCompared + 1).Select(number =>
            new TestPlace(number, $"{Name} {number}") { Street = address })]);
        var (joined, draft) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        await ExecuteAsync("""
            INSERT INTO provider.businesses (id, display_name, slug, source, publication_status, primary_category_id)
            VALUES (@joined, @joinedName, 'st083-joined', 'FIRST_PARTY', 'PUBLISHED', @Plumbing::uuid),
                   (@draft, @Name, 'st083-draft', 'FIRST_PARTY', 'DRAFT', @Plumbing::uuid);
            INSERT INTO provider.branches (id, business_id, name, location_type, public_point, public_address_text,
              locality_id, location_source, status)
            SELECT gen_random_uuid(), business_id, 'Main shop', 'STOREFRONT',
                   ST_GeogFromText('POINT(77.6245 12.9352)'), @address, listed.locality_id, 'OSM', status
            FROM (VALUES (@joined, 'PUBLISHED'), (@draft, 'DRAFT')) AS shop(business_id, status),
                 (SELECT locality_id FROM provider.branches WHERE location_source = 'OSM'
                  GROUP BY locality_id ORDER BY count(*) DESC LIMIT 1) AS listed
            """, new { joined, draft, Name, joinedName = $"{Name} Koramangala", address, ProfileSeed.Plumbing });

        Assert.Equal(AddressMatches.MostCompared + 1, await ScalarAsync<int>(
            "SELECT count(*)::int FROM provider.starter_places WHERE outcome = 'TAKEN'"));
        Assert.Equal([joined], await MatchesAsync(draft));
        await SwitchAsync(true);
        Assert.DoesNotContain(joined, await MatchesAsync(draft)); // so the limit was reached, and the switch decides
    }

    private async Task<Guid[]> MatchesAsync(Guid draft)
    {
        await using var services = Services();
        var vocabulary = await services.GetRequiredService<ISearchVocabularySource>().GetAsync(CancellationToken.None);
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        return await AddressMatches.FindAsync(connection, transaction, (draft, Name), vocabulary,
            CancellationToken.None);
    }
}
