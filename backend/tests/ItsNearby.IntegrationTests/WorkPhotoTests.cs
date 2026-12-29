using System.Net;
using System.Text.Json;
using Npgsql;
using static ItsNearby.IntegrationTests.ProfileSeed;
using static ItsNearby.UnitTests.ImageBytes;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-120 (DEC-106 item 2, DEC-108; design Docs/design/ST-120-work-photo.md): someone who has no shop sends a photo of
/// their tools, or of them at work, in place of the shop front; never where a shop is on record.
/// "Closed Plumbing" is a published, unmanaged listing with a storefront.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class WorkPhotoTests(PostgresFixture database) : IAsyncLifetime
{
    private const string WorkPhoto = "WORK_PHOTO";
    private const string ShopWithoutPhoto = "SHOP_WITHOUT_PHOTO";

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

    [Fact]
    public async Task A_new_business_is_claimed_with_a_document_and_a_work_photo()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(claimant, "Meena Home Plumbing");
        var claimId = await ClaimIdAsync(host, claimant, businessId, "NEW_BUSINESS_VERIFICATION");
        await AttachAsync(host, claimant, claimId, "UDYAM_REGISTRATION", "application/pdf");

        var offered = await PhotosOfAsync(host, claimant, claimId);
        var documentOnly = await SubmitAsync(host, claimant, claimId);
        var attached = await AttachAsync(host, claimant, claimId, WorkPhoto, "image/png");
        var submitted = await SubmitAsync(host, claimant, claimId);

        Assert.Equal(["STOREFRONT_PHOTO", WorkPhoto], offered);
        Assert.Equal("evidence_required", await AuthTestHost.ErrorCodeOf(documentOnly));
        Assert.Equal(HttpStatusCode.Created, attached.StatusCode);
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
        var claim = await ProviderApiTestHost.JsonAsync(submitted);
        Assert.Equal("SUBMITTED", claim.GetProperty("status").GetString());
        Assert.Equal(WorkPhoto, claim.GetProperty("evidence")[1].GetProperty("evidenceType").GetString());
    }

    [Theory]
    [InlineData("STOREFRONT", "PUBLISHED", false)]
    [InlineData("HYBRID", "HIDDEN", false)]
    [InlineData("STOREFRONT", "DRAFT", false)]
    [InlineData("STOREFRONT", "ARCHIVED", true)]
    [InlineData("SERVICE_AREA_ONLY", "PUBLISHED", true)]
    public async Task A_work_photo_is_taken_only_where_no_shop_is_on_record(string locationType, string status,
        bool isTaken)
    {
        await using var host = new ProviderApiTestHost(database);
        await SetBranchOfClosedAsync(host, locationType, status);
        var claimant = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, claimant, ClosedBusiness, "RECLAIM_UNMANAGED");

        var offered = await PhotosOfAsync(host, claimant, claimId);
        var attached = await AttachAsync(host, claimant, claimId, WorkPhoto, "image/png");

        Assert.Equal(isTaken ? ["STOREFRONT_PHOTO", WorkPhoto] : ["STOREFRONT_PHOTO"], offered);
        Assert.Equal(isTaken ? HttpStatusCode.Created : HttpStatusCode.UnprocessableEntity, attached.StatusCode);
        if (!isTaken) Assert.Equal("invalid_state_transition", await AuthTestHost.ErrorCodeOf(attached));
    }

    [Fact]
    public async Task A_shop_added_after_the_work_photo_asks_for_its_own_photo()
    {
        await using var host = new ProviderApiTestHost(database);
        await SetBranchOfClosedAsync(host, "SERVICE_AREA_ONLY", "PUBLISHED");
        var claimant = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, claimant, ClosedBusiness, "RECLAIM_UNMANAGED");
        await AttachAsync(host, claimant, claimId, "TRADE_LICENSE", "application/pdf");
        await AttachAsync(host, claimant, claimId, WorkPhoto, "image/png");
        await SetBranchOfClosedAsync(host, "STOREFRONT", "PUBLISHED");

        var refused = await SubmitAsync(host, claimant, claimId);
        await AttachAsync(host, claimant, claimId, "STOREFRONT_PHOTO", "image/png");
        var submitted = await SubmitAsync(host, claimant, claimId);

        Assert.Equal("evidence_required", await AuthTestHost.ErrorCodeOf(refused));
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
    }

    [Fact]
    public async Task A_claim_linked_to_a_shop_takes_no_more_work_photos()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedDraftClaimAsync();
        await steps.ExecuteAsync("UPDATE provider.claim_evidence SET evidence_type = 'WORK_PHOTO' WHERE id = @id",
            new { id = claim.EvidenceIds[1] });
        var moderator = await steps.StaffAsync();

        var linked = await steps.CaseActionAsync(moderator.Token, claim, "link",
            new { businessId = ClosedBusiness, note = "Same shop as the listed Closed Plumbing." });
        var offered = await PhotosOfAsync(host, claim.ClaimantToken, claim.ClaimId.ToString());

        Assert.Equal(HttpStatusCode.OK, linked.StatusCode);
        var evidence = (await ProviderApiTestHost.JsonAsync(linked)).GetProperty("evidence");
        Assert.Contains(WorkPhoto, evidence.EnumerateArray().Select(TypeOf)); // it stays, for the staff to judge
        Assert.Equal(["STOREFRONT_PHOTO"], offered);
        var shown = await steps.JsonAsync((await steps.AdminAsync()).Token, steps.CasePath(claim));
        Assert.Contains(ShopWithoutPhoto, SignalsOf(shown));
    }

    [Fact]
    public async Task Staff_are_told_of_a_shop_that_came_after_the_work_photo()
    {
        // Security review S-1: a draft's creator may add its first shop while staff decide.
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedDraftClaimAsync();
        await steps.ExecuteAsync("UPDATE provider.claim_evidence SET evidence_type = 'WORK_PHOTO' WHERE id = @id",
            new { id = claim.EvidenceIds[1] });
        var moderator = await steps.StaffAsync();
        var before = await steps.JsonAsync(moderator.Token, steps.CasePath(claim));

        var added = await AddShopAsync(host, claim.ClaimantToken,
            before.GetProperty("business").GetProperty("id").GetString()!);
        var after = await steps.JsonAsync(moderator.Token, steps.CasePath(claim));
        await steps.ExecuteAsync("UPDATE provider.claim_evidence SET evidence_type = 'STOREFRONT_PHOTO' WHERE id = @id",
            new { id = claim.EvidenceIds[1] });
        var withItsPhoto = await steps.JsonAsync(moderator.Token, steps.CasePath(claim));

        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        Assert.DoesNotContain(ShopWithoutPhoto, SignalsOf(before));
        Assert.Contains(ShopWithoutPhoto, SignalsOf(after));
        Assert.DoesNotContain(ShopWithoutPhoto, SignalsOf(withItsPhoto));
    }

    [Fact]
    public async Task A_draft_that_already_has_a_shop_needs_the_photo_of_it()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(claimant, "Meera Tailoring");
        var added = await AddShopAsync(host, claimant, businessId);
        var claimId = await ClaimIdAsync(host, claimant, businessId, "NEW_BUSINESS_VERIFICATION");

        var offered = await PhotosOfAsync(host, claimant, claimId);

        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        Assert.Equal(["STOREFRONT_PHOTO"], offered);
    }

    [Theory]
    [InlineData("DRAFT")]
    [InlineData("REJECTED")]
    public async Task A_rival_learns_nothing_of_a_verified_business_from_what_an_old_claim_needs(string status)
    {
        // Security review S-2: the answer would change when the owner prepares a shop or hides one.
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        await SetBranchOfClosedAsync(host, "SERVICE_AREA_ONLY", "PUBLISHED");
        var rival = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, rival, ClosedBusiness, "RECLAIM_UNMANAGED");
        await steps.ExecuteAsync("""
            UPDATE provider.claims SET status = @status WHERE id = @claimId::uuid;
            UPDATE provider.businesses SET verification_status = 'VERIFIED' WHERE id = @businessId::uuid;
            """, new { status, claimId, businessId = ClosedBusiness });

        var withoutAShop = await PhotosOfAsync(host, rival, claimId);
        await SetBranchOfClosedAsync(host, "STOREFRONT", "DRAFT");
        var withAShop = await PhotosOfAsync(host, rival, claimId);

        Assert.Equal(["STOREFRONT_PHOTO"], withoutAShop);
        Assert.Equal(withoutAShop, withAShop);
    }

    [Theory]
    [InlineData("INFO_REQUESTED")]
    [InlineData("REJECTED")]
    public async Task A_work_photo_joins_a_reply_or_an_appeal_only_without_a_shop(string status)
    {
        await using var host = new ProviderApiTestHost(database);
        await SetBranchOfClosedAsync(host, "SERVICE_AREA_ONLY", "PUBLISHED");
        var claimant = await host.SignInAsync();
        var (claimId, _) = await ClaimSteps.SubmittedClaimAsync(host, database, claimant);
        await ClaimSteps.DecideAsync(database, claimId, status, "Please send another photo.");

        var taken = await AttachAsync(host, claimant, claimId, WorkPhoto, "image/png");
        await SetBranchOfClosedAsync(host, "HYBRID", "PUBLISHED");
        var refused = await AttachAsync(host, claimant, claimId, WorkPhoto, "image/png");

        Assert.Equal(HttpStatusCode.Created, taken.StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Equal("invalid_state_transition", await AuthTestHost.ErrorCodeOf(refused));
    }

    [Fact]
    public async Task A_work_photo_is_an_image_and_says_nothing_of_where_it_was_taken()
    {
        await using var host = new ProviderApiTestHost(database);
        await SetBranchOfClosedAsync(host, "SERVICE_AREA_ONLY", "PUBLISHED");
        var claimant = await host.SignInAsync();
        var claimId = await ClaimIdAsync(host, claimant, ClosedBusiness, "RECLAIM_UNMANAGED");
        var photoAtHome = await EvidenceFiles.UploadAsync(host, database, claimant, "image/jpeg",
            content: Jpeg(ExifSegment(GpsTiff(12.90031, 77.6))), businessId: ClosedBusiness);

        var pdf = await AttachAsync(host, claimant, claimId, WorkPhoto, "application/pdf");
        var attached = await AttachFileAsync(host, claimant, claimId, WorkPhoto, photoAtHome);

        Assert.Equal("evidence_not_ready", await AuthTestHost.ErrorCodeOf(pdf));
        Assert.Equal(HttpStatusCode.Created, attached.StatusCode);
        var steps = new VerificationSteps(host, database);
        var id = (await ProviderApiTestHost.JsonAsync(attached)).GetProperty("id").GetGuid();
        Assert.Equal("NO_STOREFRONT", await steps.ScalarAsync<string>(
            "SELECT geotag_band FROM media.media_assets WHERE id = @id", new { id = Guid.Parse(photoAtHome) }));
        Assert.Null(await steps.ScalarAsync<string?>(
            "SELECT geotag_band FROM provider.claim_evidence WHERE id = @id", new { id }));
    }

    [Fact]
    public async Task The_database_still_refuses_a_kind_it_does_not_know()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedDraftClaimAsync();

        var refused = await Assert.ThrowsAsync<PostgresException>(() => steps.ExecuteAsync(
            "UPDATE provider.claim_evidence SET evidence_type = 'SELFIE' WHERE id = @id",
            new { id = claim.EvidenceIds[1] }));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
    }

    /// <summary>
    /// Closed Plumbing's one branch becomes this; a service area and a new draft have no public point.
    /// </summary>
    private Task SetBranchOfClosedAsync(ProviderApiTestHost host, string locationType, string status) =>
        new VerificationSteps(host, database).ExecuteAsync("""
            UPDATE provider.branches
            SET location_type = @locationType, status = @status,
                public_point = CASE WHEN @locationType <> 'SERVICE_AREA_ONLY' AND @status <> 'DRAFT'
                                    THEN ST_GeogFromText('POINT(77.6 12.9)') END
            WHERE id = @id::uuid
            """, new { locationType, status, id = BranchOfClosed });

    /// <summary>A draft's creator adds a shop that customers can visit (API-40.6).</summary>
    private static Task<HttpResponseMessage> AddShopAsync(ProviderApiTestHost host, string creator,
        string businessId) => host.PostAsync("/v1/provider/branches", creator, new
        {
            businessId,
            name = "Meera Tailoring",
            locationType = "STOREFRONT",
            publicLocation = new
            {
                addressText = "12, 80 Feet Road", source = "OWNER_GPS", lat = 12.9355, lon = 77.6248, accuracyM = 15
            },
            localityId = Koramangala,
            pincode = "560034"
        });

    private static IEnumerable<string?> SignalsOf(JsonElement shown) =>
        shown.GetProperty("riskSignals").EnumerateArray().Select(signal => signal.GetString());

    private static async Task<string> ClaimIdAsync(ProviderApiTestHost host, string claimant, string businessId,
        string claimType)
    {
        var response = await host.ClaimAsync(claimant, businessId, claimType);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ProviderApiTestHost.JsonAsync(response)).GetProperty("id").GetString()!;
    }

    /// <summary>The photos the claim's read says it takes, in its order (API-40.21).</summary>
    private static async Task<string[]> PhotosOfAsync(ProviderApiTestHost host, string claimant, string claimId)
    {
        var read = await host.SendAsync(HttpMethod.Get, $"/v1/provider/claims/{claimId}", claimant);
        var groups = (await ProviderApiTestHost.JsonAsync(read)).GetProperty("requiredEvidence").EnumerateArray();
        var photos = groups.Single(group => group.GetProperty("kind").GetString() == "PRESENCE");
        return [.. photos.GetProperty("anyOf").EnumerateArray().Select(type => type.GetString()!)];
    }

    private async Task<HttpResponseMessage> AttachAsync(ProviderApiTestHost host, string claimant, string claimId,
        string evidenceType, string mimeType) =>
        await AttachFileAsync(host, claimant, claimId, evidenceType,
            await EvidenceFiles.UploadAsync(host, database, claimant, mimeType));

    private static Task<HttpResponseMessage> AttachFileAsync(ProviderApiTestHost host, string claimant,
        string claimId, string evidenceType, string mediaId) =>
        host.PostAsync($"/v1/provider/claims/{claimId}/evidence", claimant,
            new { evidenceType, mediaAssetId = mediaId, reference = (string?)null });

    private static Task<HttpResponseMessage> SubmitAsync(ProviderApiTestHost host, string claimant,
        string claimId) => host.PostAsync($"/v1/provider/claims/{claimId}/submit", claimant);

    private static string? TypeOf(JsonElement evidence) => evidence.GetProperty("evidenceType").GetString();
}
