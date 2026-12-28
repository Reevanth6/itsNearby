using System.Net;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// PROV-01.1 (ST-119 design §2.4): the listings a claimant's draft may already be in, for staff: by its name, by the
/// phones its page shows, and by its public address in the same locality with a name partly the same. The seeded
/// listing is "Closed Plumbing", at 12, 80 Feet Road, Koramangala.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class LinkCandidateTests(PostgresFixture database) : IAsyncLifetime
{
    /// <summary>pg_trgm calls it 0.5 like "Closed Plumbing": too little by name alone.</summary>
    private const string PartlyTheSame = "Closed Plumbing Hardware Stores";

    /// <summary>0.26 like it: another business.</summary>
    private const string AnotherName = "Ravi Plumbing Hardware Mart";

    private const string Address = "No. 12, 80 ft rd, Bengaluru 560034";
    private const string ListedPhone = "+919845012345";
    private const string DraftBranchId = "0194c040-0000-7000-8002-000000000001";

    public async Task InitializeAsync()
    {
        await WriteAsync(database.DataSource);
        await EvidenceFiles.DeleteAllAsync(database);
    }

    public async Task DisposeAsync()
    {
        await DeleteAsync(database.DataSource);
        await EvidenceFiles.DeleteAllAsync(database);
    }

    [Theory]
    [InlineData(PartlyTheSame, Address, true, true)]
    [InlineData(PartlyTheSame, "14, 80 Feet Road", true, false)] // next door
    [InlineData(AnotherName, Address, true, false)]              // two businesses in one building
    [InlineData(PartlyTheSame, Address, false, false)]           // the same words in another locality
    public async Task A_listing_at_the_drafts_address_with_a_name_partly_the_same_can_be_linked(string name,
        string address, bool isSameLocality, bool isCandidate)
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        await ListAtAsync(steps, "12, 80 Feet Road");
        var claim = await steps.SubmittedDraftClaimAsync(name);
        await AddDraftBranchAsync(steps, claim, address);
        if (!isSameLocality)
            await steps.ExecuteAsync("""
                UPDATE provider.branches SET locality_id = (SELECT id FROM taxonomy.localities
                  WHERE id <> @Koramangala::uuid ORDER BY id LIMIT 1) WHERE id = @DraftBranchId::uuid
                """, new { Koramangala, DraftBranchId });
        var moderator = await steps.StaffAsync();

        var candidates = await CandidatesAsync(steps, moderator, claim);
        var linked = await LinkAsync(steps, moderator, claim);

        Assert.Equal(isCandidate ? [(ClosedBusiness, "HIGH")] : [], candidates);
        // The link looks again, under its locks, with the same eyes.
        if (isCandidate) Assert.Equal(HttpStatusCode.OK, linked.StatusCode);
        else Assert.Equal("not_a_link_candidate", await AuthTestHost.ErrorCodeOf(linked));
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)] // a number its owner keeps to themselves is compared with nothing
    public async Task A_listing_with_a_phone_the_drafts_page_shows_can_be_linked(bool isPublic, bool isCandidate)
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        await AddPhoneAsync(steps, BranchOfClosed, isPublic: true);
        var claim = await steps.SubmittedDraftClaimAsync(AnotherName);
        await AddDraftBranchAsync(steps, claim, address: null);
        await AddPhoneAsync(steps, DraftBranchId, isPublic);

        var candidates = await CandidatesAsync(steps, await steps.StaffAsync(), claim);

        Assert.Equal(isCandidate ? [(ClosedBusiness, "HIGH")] : [], candidates);
    }

    [Fact]
    public async Task The_same_address_comes_before_names_that_are_only_alike()
    {
        // A common name has more look-alikes across the city than the list holds.
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        await ListAtAsync(steps, "12, 80 Feet Road");
        await steps.ExecuteAsync("""
            INSERT INTO provider.businesses (id, display_name, slug, source, publication_status, primary_category_id)
            SELECT ('0194c040-0000-7000-8003-' || lpad(n::text, 12, '0'))::uuid, @PartlyTheSame, 'st119-alike-' || n,
                   'FIRST_PARTY', 'PUBLISHED', @Plumbing::uuid
            FROM generate_series(1, 6) AS n
            """, new { PartlyTheSame, Plumbing });
        var claim = await steps.SubmittedDraftClaimAsync(PartlyTheSame);
        await AddDraftBranchAsync(steps, claim, Address);

        var candidates = await CandidatesAsync(steps, await steps.StaffAsync(), claim);

        Assert.Equal(5, candidates.Count);
        Assert.Equal((ClosedBusiness, "HIGH"), candidates[0]);
    }

    [Theory]
    [InlineData(DraftBranchId)]
    [InlineData(BranchOfClosed)]
    public async Task A_place_that_either_of_them_took_down_is_not_compared(string takenDown)
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        await ListAtAsync(steps, "12, 80 Feet Road");
        await AddPhoneAsync(steps, BranchOfClosed, isPublic: true);
        var claim = await steps.SubmittedDraftClaimAsync(PartlyTheSame);
        await AddDraftBranchAsync(steps, claim, Address);
        await AddPhoneAsync(steps, DraftBranchId, isPublic: true);
        await steps.ExecuteAsync("""
            UPDATE provider.branches SET status = 'ARCHIVED', archived_at = now(),
              public_point = ST_GeogFromText('POINT(77.6 12.9)') WHERE id = @takenDown::uuid
            """, new { takenDown });

        Assert.Empty(await CandidatesAsync(steps, await steps.StaffAsync(), claim));
    }

    [Fact]
    public async Task The_claimant_is_told_nothing_of_the_address()
    {
        // ST-050 security S-3: their own check compares what they typed there, a name and a phone.
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        await ListAtAsync(steps, "12, 80 Feet Road");
        var claim = await steps.SubmittedDraftClaimAsync(PartlyTheSame);
        await AddDraftBranchAsync(steps, claim, Address);

        var check = await host.SendAsync(HttpMethod.Post, "/v1/provider/businesses/duplicate-check",
            claim.ClaimantToken, new { name = PartlyTheSame, categoryId = Plumbing });
        var read = await host.SendAsync(HttpMethod.Get, $"/v1/provider/claims/{claim.ClaimId}", claim.ClaimantToken);

        Assert.DoesNotContain(ClosedBusiness, await check.Content.ReadAsStringAsync());
        Assert.DoesNotContain(ClosedBusiness, await read.Content.ReadAsStringAsync());
    }

    private static Task ListAtAsync(VerificationSteps steps, string address) => steps.ExecuteAsync("""
        UPDATE provider.branches SET public_address_text = @address, locality_id = @Koramangala::uuid
        WHERE id = @BranchOfClosed::uuid
        """, new { address, Koramangala, BranchOfClosed });

    /// <summary>The draft's own shop, as its owner typed it after the business was made.</summary>
    private static Task AddDraftBranchAsync(VerificationSteps steps, SubmittedClaim claim, string? address) =>
        steps.ExecuteAsync("""
            INSERT INTO provider.branches (id, business_id, name, location_type, public_address_text, locality_id)
            SELECT @DraftBranchId::uuid, business_id, 'Main shop', 'STOREFRONT', @address, @Koramangala::uuid
            FROM provider.claims WHERE id = @ClaimId
            """, new { DraftBranchId, address, Koramangala, claim.ClaimId });

    private static Task AddPhoneAsync(VerificationSteps steps, string branchId, bool isPublic) => steps.ExecuteAsync("""
        INSERT INTO provider.branch_contacts (id, branch_id, kind, value, is_public, source)
        VALUES (gen_random_uuid(), @branchId::uuid, 'PHONE', @ListedPhone, @isPublic, 'PROVIDER')
        """, new { branchId, ListedPhone, isPublic });

    private static async Task<IReadOnlyList<(string BusinessId, string Score)>> CandidatesAsync(
        VerificationSteps steps, StaffMember moderator, SubmittedClaim claim) =>
        (await steps.JsonAsync(moderator.Token, steps.CasePath(claim))).GetProperty("linkCandidates")
            .EnumerateArray().Select(candidate => (candidate.GetProperty("businessId").GetString()!,
                candidate.GetProperty("matchScore").GetString()!)).ToList();

    private static Task<HttpResponseMessage> LinkAsync(VerificationSteps steps, StaffMember moderator,
        SubmittedClaim claim) => steps.CaseActionAsync(moderator.Token, claim, "link",
        new { businessId = ClosedBusiness, note = "The same shop at the same address." });
}
