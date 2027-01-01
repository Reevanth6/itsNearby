using System.Net;
using Dapper;
using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-064 slice 0 (DEC-078, DEC-123; 08 §5 Q2, Q4, Q5, Q6, Q8, Q9, Q11, Q13): no business enters a category whose
/// rule isn't built, by any way in: a new draft, a category added to a business, a claim sent in, a claim approved.
/// One already there, or closed or hidden later, stays and can still be edited.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ClosedCategoryTests(PostgresFixture database) : BusinessProfileTestBase(database)
{
    private const int Clinics = 9002, Dentist = 9004, Cooks = 21005, Electrician = 12, Lawyers = 16003, Notary = 16004;

    private static readonly object Approve = new { decision = "APPROVE", reasonCode = "DOCUMENTS_VERIFIED" };

    [Fact]
    public async Task Exactly_the_agreed_categories_are_closed_and_what_inherits_from_them()
    {
        await using var host = Host();
        var book = await host.Auth.Services.GetRequiredService<ICategoryRuleSource>().GetAsync(CancellationToken.None);
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var categories = await connection.QueryAsync<(Guid Id, string Slug)>(
            "SELECT id, slug::text FROM taxonomy.categories WHERE is_active");

        var closed = categories.Where(category => book.Find(category.Id) is { IsClosedToBusinesses: true })
            .Select(category => category.Slug).Order(StringComparer.Ordinal);

        Assert.Equal(new[]
        {
            // DEC-078's seventeen.
            "ayush", "babysitters-nannies", "banks-atms", "clinics-doctors", "cooks", "documentation-agents",
            "elder-care-attendants", "gold-loan", "home-made-food-tiffin", "home-tutors", "hospitals-nursing-homes",
            "maids-housekeeping", "money-exchange", "personal-drivers", "real-estate-agents",
            "rto-documentation-agents", "spa-massage",
            // The six kinds of doctor under Clinics & doctors.
            "dentist", "dermatologist", "ent-specialist", "general-physician", "gynaecologist", "paediatrician"
        }.Order(StringComparer.Ordinal), closed);
    }

    [Fact]
    public async Task Every_category_that_needs_a_credential_is_closed()
    {
        // A credential added to a category later must not open it unchecked.
        await using var connection = await Database.DataSource.OpenConnectionAsync();

        var open = await connection.QueryAsync<string>("""
            SELECT category.slug::text FROM taxonomy.category_profiles profile
            JOIN taxonomy.categories category ON category.id = profile.category_id
            WHERE profile.required_credential <> 'NONE' AND profile.is_closed_to_businesses IS NOT TRUE
            """);

        Assert.Empty(open);
    }

    [Theory]
    [InlineData(Clinics, null, "Clinics & doctors")]
    [InlineData(Dentist, null, "Dentist")] // inherited
    [InlineData(11, Cooks, "Cooks")] // beside an open main category
    public async Task A_new_business_can_t_start_in_a_closed_category(int primary, int? also, string named)
    {
        await using var host = Host();
        var owner = await host.SignInAsUserAsync();

        var refused = await host.PostAsync("/v1/provider/businesses", owner.Token, new
        {
            displayName = "Shanthi Care", primaryCategoryId = IdOf(primary), acknowledgeDuplicates = true,
            categoryIds = also is { } second ? new[] { IdOf(second) } : []
        });

        await AssertClosedAsync(refused, named);
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT count(*)::int FROM provider.businesses WHERE created_by = @id", owner.UserId));
    }

    [Theory]
    [InlineData(Lawyers)]
    [InlineData(Notary)]
    public async Task A_new_business_can_t_start_in_a_hidden_category(int hidden)
    {
        // BUG-103, DEC-122: for a business it isn't there at all, so the answer doesn't name it.
        await using var host = Host();
        var owner = await host.SignInAsUserAsync();

        var refused = await host.PostAsync("/v1/provider/businesses", owner.Token,
            new { displayName = "Shanthi Care", primaryCategoryId = IdOf(hidden), acknowledgeDuplicates = true });

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var field = Assert.Single((await AuthTestHost.ReadJsonAsync(refused)).GetProperty("errors").EnumerateArray());
        Assert.Equal("categoryIds", field.GetProperty("field").GetString());
    }

    [Fact]
    public async Task Lawyers_and_notaries_stay_closed_when_they_are_shown_again()
    {
        // DEC-123 beside DEC-122: switching a hidden category on (0092) must not open it to businesses.
        await using var connection = await Database.DataSource.OpenConnectionAsync();

        var closed = await connection.QueryAsync<string>("""
            SELECT category.slug::text FROM taxonomy.category_profiles profile
            JOIN taxonomy.categories category ON category.id = profile.category_id
            WHERE profile.is_closed_to_businesses AND category.slug IN ('lawyers-advocates', 'notary')
            ORDER BY 1
            """);

        Assert.Equal(["lawyers-advocates", "notary"], closed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // its only one, so its main one
    public async Task A_business_filed_under_a_category_that_gets_hidden_loses_only_the_category(bool isOnlyOne)
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        await EnterAsync(ready.BusinessId, Notary);
        if (isOnlyOne) await KeepOnlyAsync(ready.BusinessId, Notary);

        var page = await AuthTestHost.ReadJsonAsync(
            await host.Auth.Client.GetAsync($"/v1/businesses/{ready.BusinessId}"));
        await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId, new { description = "Open on Sundays" });
        Assert.Contains(IdOf(Notary), await CategoriesAsync(ready.BusinessId));
        await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId,
            new { primaryCategoryId = IdOf(11), categoryIds = new[] { IdOf(11) } });
        var back = await PatchAsync(host, ready.Owner.Token, ready.BusinessId,
            await BusinessVersionAsync(ready.BusinessId), new { categoryIds = new[] { IdOf(11), IdOf(Notary) } });

        // Customers see the business without it; its owner can save, and can leave it, but not come back.
        Assert.Equal(isOnlyOne ? [] : [IdOf(11)],
            page.GetProperty("categories").EnumerateArray().Select(shown => shown.GetProperty("id").GetGuid()));
        Assert.Equal([IdOf(11)], await CategoriesAsync(ready.BusinessId));
        Assert.Equal(HttpStatusCode.BadRequest, back.StatusCode);
    }

    [Fact]
    public async Task A_verified_business_can_t_add_a_closed_category_or_move_its_main_one_there()
    {
        // The plumber who becomes a clinic, with the Verified badge.
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);

        foreach (var change in new object[]
                 {
                     new { categoryIds = new[] { IdOf(11), IdOf(Clinics) } }, new { primaryCategoryId = IdOf(Dentist) }
                 })
        {
            var refused = await PatchAsync(host, ready.Owner.Token, ready.BusinessId,
                await BusinessVersionAsync(ready.BusinessId), change);
            Assert.Equal("category_closed", await AuthTestHost.ErrorCodeOf(refused));
            Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        }

        Assert.DoesNotContain(IdOf(Clinics), await CategoriesAsync(ready.BusinessId));
        await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId,
            new { categoryIds = new[] { IdOf(11), IdOf(Electrician) } });
        Assert.Contains(IdOf(Electrician), await CategoriesAsync(ready.BusinessId));
    }

    [Fact]
    public async Task A_business_already_in_a_closed_category_can_still_be_edited_and_can_leave_it()
    {
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        await EnterAsync(ready.BusinessId, Clinics);

        await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId, new { description = "Open on Sundays" });
        Assert.Contains(IdOf(Clinics), await CategoriesAsync(ready.BusinessId));
        await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId, new { categoryIds = new[] { IdOf(11) } });
        Assert.DoesNotContain(IdOf(Clinics), await CategoriesAsync(ready.BusinessId));

        // Out is out: coming back is adding it.
        var back = await PatchAsync(host, ready.Owner.Token, ready.BusinessId,
            await BusinessVersionAsync(ready.BusinessId), new { categoryIds = new[] { IdOf(11), IdOf(Clinics) } });
        await AssertClosedAsync(back, "Clinics & doctors");
    }

    [Fact]
    public async Task A_claim_isn_t_sent_in_or_approved_while_the_business_is_in_a_closed_category()
    {
        await using var host = Host();
        var steps = new VerificationSteps(host, Database);
        var moderator = await steps.StaffAsync();
        var owner = await host.SignInAsUserAsync();
        var draft = Guid.Parse(await host.CreateDraftAsync(owner.Token, "Nethra Works"));
        var claimed = await host.ClaimAsync(owner.Token, draft.ToString(), "NEW_BUSINESS_VERIFICATION");
        var claimId = (await ProviderApiTestHost.JsonAsync(claimed)).GetProperty("id").GetGuid();
        await EnterAsync(draft, Clinics);

        await AssertClosedAsync(await host.PostAsync($"/v1/provider/claims/{claimId}/submit", owner.Token),
            "Clinics & doctors");

        // The category arrives while a claim waits.
        var waiting = await steps.SubmittedOwnPublishedClaimAsync();
        var business = await BusinessOfAsync(waiting.ClaimId);
        await EnterAsync(business, Dentist);
        await AssertClosedAsync(await steps.DecideAsync(moderator.Token, waiting, Approve), "Dentist");
        Assert.Equal("UNVERIFIED", await ScalarAsync<string>(
            "SELECT verification_status FROM provider.businesses WHERE id = @id", business));

        // Once it leaves the category, the same claim is approved.
        await steps.ExecuteAsync(
            "DELETE FROM provider.business_categories WHERE business_id = @business AND category_id = @category",
            new { business, category = IdOf(Dentist) });
        Assert.Equal(HttpStatusCode.OK, (await steps.DecideAsync(moderator.Token, waiting, Approve)).StatusCode);
    }

    [Fact]
    public async Task A_claim_isn_t_opened_on_a_business_in_a_closed_category_so_no_papers_are_uploaded()
    {
        await using var host = Host();
        await using var listings = await SampleListings.WriteAsync(Database);
        await EnterAsync(Guid.Parse(ProfileSeed.ClosedBusiness), Clinics); // a public listing nobody has claimed
        var claimant = await host.SignInAsUserAsync();

        await AssertClosedAsync(await host.ClaimAsync(claimant.Token, ProfileSeed.ClosedBusiness, null),
            "Clinics & doctors");

        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT count(*)::int FROM provider.claims WHERE claimant_user_id = @id", claimant.UserId));
    }

    [Fact]
    public async Task A_claim_linked_to_a_listing_in_a_closed_category_isn_t_approved()
    {
        await using var host = Host();
        await using var listings = await SampleListings.WriteAsync(Database);
        var steps = new VerificationSteps(host, Database);
        var claim = await steps.SubmittedDraftClaimAsync();
        await EnterAsync(Guid.Parse(ProfileSeed.ClosedBusiness), Dentist);
        var linker = await steps.AdminAsync();
        var decider = await steps.AdminAsync();
        var linked = await steps.CaseActionAsync(linker.Token, claim, "link",
            new { businessId = ProfileSeed.ClosedBusiness, note = "Same shop as the listed Closed Plumbing." });
        Assert.Equal(HttpStatusCode.OK, linked.StatusCode);

        await AssertClosedAsync(await steps.DecideAsync(decider.Token, claim, Approve), "Dentist");
    }

    [Fact]
    public async Task A_category_closed_while_a_claim_waits_stops_its_approval()
    {
        // By its profile row alone, as a later migration would, read by an API that starts after it.
        await using var host = Host();
        var steps = new VerificationSteps(host, Database);
        var moderator = await steps.StaffAsync();
        var claim = await steps.SubmittedOwnPublishedClaimAsync();
        await SetClosedAsync(steps, true);
        try
        {
            await using var later = Host();
            await AssertClosedAsync(await new VerificationSteps(later, Database).DecideAsync(moderator.Token, claim,
                Approve), "Plumbing");
        }
        finally
        {
            await SetClosedAsync(steps, null);
        }
    }

    [Fact]
    public async Task Someone_with_no_business_in_it_learns_nothing_of_a_closed_category()
    {
        await using var host = Host();
        var steps = new VerificationSteps(host, Database);
        var ready = await PublishedBranchAsync(host);
        var stranger = await host.SignInAsUserAsync();
        var claim = await steps.SubmittedOwnPublishedClaimAsync();
        var business = await BusinessOfAsync(claim.ClaimId);
        await EnterAsync(business, Clinics);
        var party = await steps.StaffAsync();
        await steps.GrantBusinessRoleAsync(party.UserId, business);

        var patched = await PatchAsync(host, stranger.Token, ready.BusinessId,
            await BusinessVersionAsync(ready.BusinessId), new { categoryIds = new[] { IdOf(Clinics) } });
        var submitted = await host.PostAsync($"/v1/provider/claims/{claim.ClaimId}/submit", stranger.Token);
        var decided = await steps.DecideAsync(party.Token, claim, Approve);

        Assert.Equal(HttpStatusCode.NotFound, patched.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, submitted.StatusCode);
        Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(decided));
    }

    [Fact]
    public async Task A_claim_in_a_closed_category_can_still_be_rejected()
    {
        await using var host = Host();
        var steps = new VerificationSteps(host, Database);
        var moderator = await steps.StaffAsync();
        var claim = await steps.SubmittedOwnPublishedClaimAsync();
        await EnterAsync(await BusinessOfAsync(claim.ClaimId), Clinics);

        var rejected = await steps.DecideAsync(moderator.Token, claim,
            new { decision = "REJECT", reasonCode = "OTHER", note = "We can't list clinics yet." });

        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
    }

    [Fact]
    public async Task A_category_that_is_no_longer_shown_isn_t_approved_either()
    {
        await using var host = Host();
        var steps = new VerificationSteps(host, Database);
        var moderator = await steps.StaffAsync();
        var claim = await steps.SubmittedOwnPublishedClaimAsync();
        var gone = Guid.CreateVersion7();
        await steps.ExecuteAsync("""
            INSERT INTO provider.business_categories (business_id, category_id, is_primary)
            VALUES (@business, @gone, false)
            """, new { business = await BusinessOfAsync(claim.ClaimId), gone });

        await AssertClosedAsync(await steps.DecideAsync(moderator.Token, claim, Approve),
            $"Category {gone}, no longer shown");
    }

    [Fact]
    public async Task The_category_list_and_page_say_which_are_closed()
    {
        await using var host = Host();

        var listed = await AuthTestHost.ReadJsonAsync(
            await host.Auth.Client.GetAsync("/v1/categories?cluster=HEALTH_MEDICAL"));
        var page = await AuthTestHost.ReadJsonAsync(await host.Auth.Client.GetAsync($"/v1/categories/{IdOf(Dentist)}"));

        var closed = listed.GetProperty("items").EnumerateArray().ToDictionary(
            item => item.GetProperty("slug").GetString()!,
            item => item.GetProperty("isClosedToBusinesses").GetBoolean());
        Assert.True(closed["clinics-doctors"]);
        Assert.False(closed["pharmacy"]);
        Assert.True(page.GetProperty("profile").GetProperty("isClosedToBusinesses").GetBoolean());
    }

    /// <summary>The sample listings of <see cref="ProfileSeed"/>, there until the test ends.</summary>
    private sealed class SampleListings(PostgresFixture database) : IAsyncDisposable
    {
        public static async Task<SampleListings> WriteAsync(PostgresFixture database)
        {
            await ProfileSeed.WriteAsync(database.DataSource);
            await EvidenceFiles.DeleteAllAsync(database);
            return new SampleListings(database);
        }

        public async ValueTask DisposeAsync()
        {
            await ProfileSeed.DeleteAsync(database.DataSource);
            await EvidenceFiles.DeleteAllAsync(database);
        }
    }

    private static async Task AssertClosedAsync(HttpResponseMessage response, string named)
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = await AuthTestHost.ReadJsonAsync(response);
        Assert.Equal("category_closed", problem.GetProperty("code").GetString());
        Assert.Equal($"{named}: we can't list this kind of business yet.", problem.GetProperty("detail").GetString());
        var field = Assert.Single(problem.GetProperty("errors").EnumerateArray());
        Assert.Equal("categoryIds", field.GetProperty("field").GetString());
        Assert.Equal("category_closed", field.GetProperty("code").GetString());
    }

    /// <summary>A launch catalogue category's id (migration 0015): the number is its last digits.</summary>
    private static Guid IdOf(int number) => Guid.Parse($"0193b000-0000-7000-8000-{number:D12}");

    private async Task EnterAsync(Guid businessId, int category)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO provider.business_categories (business_id, category_id, is_primary)
            VALUES (@businessId, @category, false)
            """, new { businessId, category = IdOf(category) });
    }

    private async Task KeepOnlyAsync(Guid businessId, int category)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            DELETE FROM provider.business_categories WHERE business_id = @businessId AND category_id <> @category;
            UPDATE provider.business_categories SET is_primary = true WHERE business_id = @businessId;
            UPDATE provider.businesses SET primary_category_id = @category WHERE id = @businessId;
            """, new { businessId, category = IdOf(category) });
    }

    private async Task<List<Guid>> CategoriesAsync(Guid businessId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<Guid>(
            "SELECT category_id FROM provider.business_categories WHERE business_id = @businessId",
            new { businessId })).ToList();
    }

    private static Task SetClosedAsync(VerificationSteps steps, bool? isClosed) => steps.ExecuteAsync(
        "UPDATE taxonomy.category_profiles SET is_closed_to_businesses = @isClosed WHERE category_id = @plumbing",
        new { isClosed, plumbing = IdOf(11) });

    private Task<Guid> BusinessOfAsync(Guid claimId) =>
        ScalarAsync<Guid>("SELECT business_id FROM provider.claims WHERE id = @id", claimId);
}
