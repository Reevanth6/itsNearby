using System.Net;
using System.Security.Cryptography;
using Dapper;
using ItsNearby.Adapters.Fakes;
using ItsNearby.Modules.Media;
using Microsoft.Extensions.DependencyInjection;
using static ItsNearby.IntegrationTests.ProfileSeed;
using static ItsNearby.UnitTests.ImageBytes;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-052 slice 4 (design §19–§22; security review ST-052 Q3, S-6..S-9): a storefront photo is measured against the
/// business its upload names and stripped of its metadata at scan; the band reaches a claim only on that business,
/// and staff alone see it. Closed Plumbing's storefront is at 12.9 N, 77.6 E.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class GeotagEvidenceTests(PostgresFixture database) : IAsyncLifetime
{
    private static readonly byte[] PhotoAtTheStorefront = Jpeg(ExifSegment(GpsTiff(12.90031, 77.6)));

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
    public async Task A_photo_is_measured_against_the_named_business_and_stored_without_its_metadata()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();

        var mediaId = await EvidenceFiles.UploadAsync(host, database, claimant, "image/jpeg",
            content: PhotoAtTheStorefront, businessId: ClosedBusiness);

        var asset = await AssetAsync(mediaId);
        Assert.Equal(("READY", "WITHIN_100_M"), (asset.Status, asset.GeotagBand));
        Assert.Equal(Guid.Parse(ClosedBusiness), asset.GeotagBusinessId);
        var stored = await StoredBytesAsync(host, asset.ObjectKey);
        Assert.Equal(Jpeg(), stored);
        Assert.Null(ExifGps.Read("image/jpeg", stored));
        Assert.Equal(stored.Length, asset.SizeBytes);
        Assert.Equal(SHA256.HashData(stored), asset.Sha256);
        Assert.DoesNotContain("12.9003", asset.RowText); // the point is kept nowhere in the row,
        Assert.Empty(await ColumnsThatCouldHoldAPointAsync()); // and the table has no column that could hold it
        var media = await host.SendAsync(HttpMethod.Get, $"/v1/media/{mediaId}", claimant);
        Assert.DoesNotContain("geotag", await media.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(null, "NOT_MEASURED")]
    [InlineData("0194c040-0000-7000-8000-00000000ffff", "NO_STOREFRONT")]
    public async Task A_photo_naming_no_business_or_one_without_a_storefront_has_its_band(string? businessId,
        string band)
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();

        var mediaId = await EvidenceFiles.UploadAsync(host, database, claimant, "image/jpeg",
            content: PhotoAtTheStorefront, businessId: businessId);

        Assert.Equal(band, (await AssetAsync(mediaId)).GeotagBand);
    }

    [Fact]
    public async Task A_pdf_has_no_band_and_a_png_without_its_end_is_blocked()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();

        var pdf = await EvidenceFiles.UploadAsync(host, database, claimant, "application/pdf",
            businessId: ClosedBusiness);
        var broken = await EvidenceFiles.UploadAsync(host, database, claimant, "image/png", content: Png()[..^12],
            businessId: ClosedBusiness);

        var (pdfAsset, brokenAsset) = (await AssetAsync(pdf), await AssetAsync(broken));
        Assert.Equal(("READY", null), (pdfAsset.Status, pdfAsset.GeotagBand));
        Assert.Equal(("BLOCKED", "decode_failed"), (brokenAsset.Status, brokenAsset.BlockReason));
    }

    [Theory]
    [InlineData(ClosedBusiness, "WITHIN_100_M")]
    [InlineData(MainBusiness, "NOT_MEASURED")]
    public async Task A_claim_takes_the_band_only_when_it_was_measured_against_its_business(string namedBusiness,
        string band)
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var created = await host.ClaimAsync(claimant, ClosedBusiness, "RECLAIM_UNMANAGED");
        var claimId = (await ProviderApiTestHost.JsonAsync(created)).GetProperty("id").GetGuid();
        var mediaId = await EvidenceFiles.UploadAsync(host, database, claimant, "image/jpeg",
            content: PhotoAtTheStorefront, businessId: namedBusiness);

        var attached = await host.SendAsync(HttpMethod.Post, $"/v1/provider/claims/{claimId}/evidence", claimant,
            new { evidenceType = "STOREFRONT_PHOTO", mediaAssetId = mediaId, reference = (string?)null });
        var claim = await host.SendAsync(HttpMethod.Get, $"/v1/provider/claims/{claimId}", claimant);

        Assert.Equal(HttpStatusCode.Created, attached.StatusCode);
        var evidenceId = (await ProviderApiTestHost.JsonAsync(attached)).GetProperty("id").GetGuid();
        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Equal(band, await connection.ExecuteScalarAsync<string>(
            "SELECT geotag_band FROM provider.claim_evidence WHERE id = @evidenceId", new { evidenceId }));
        // S-9: the claimant never sees the band, so can't tune a forged point until it reads near.
        Assert.DoesNotContain("geotag", await attached.Content.ReadAsStringAsync(),
            StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("geotag", await claim.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_document_on_an_image_keeps_no_band()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var created = await host.ClaimAsync(claimant, ClosedBusiness, "RECLAIM_UNMANAGED");
        var claimId = (await ProviderApiTestHost.JsonAsync(created)).GetProperty("id").GetGuid();
        var mediaId = await EvidenceFiles.UploadAsync(host, database, claimant, "image/jpeg",
            content: PhotoAtTheStorefront, businessId: ClosedBusiness);

        var attached = await host.SendAsync(HttpMethod.Post, $"/v1/provider/claims/{claimId}/evidence", claimant,
            new { evidenceType = "UTILITY_BILL", mediaAssetId = mediaId, reference = (string?)null });

        var evidenceId = (await ProviderApiTestHost.JsonAsync(attached)).GetProperty("id").GetGuid();
        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Null(await connection.ExecuteScalarAsync<string>(
            "SELECT geotag_band FROM provider.claim_evidence WHERE id = @evidenceId", new { evidenceId }));
    }

    [Fact]
    public async Task Staff_see_the_band_and_a_far_photo_is_a_risk_signal()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var moderator = await steps.StaffAsync();
        await steps.ExecuteAsync("UPDATE provider.claim_evidence SET geotag_band = 'OVER_1_KM' WHERE id = @id",
            new { id = claim.EvidenceIds[1] });

        var found = await steps.JsonAsync(moderator.Token, steps.CasePath(claim));

        var evidence = found.GetProperty("evidence");
        Assert.Equal("OVER_1_KM", evidence[1].GetProperty("geotagBand").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, evidence[0].GetProperty("geotagBand").ValueKind);
        var signals = found.GetProperty("riskSignals").EnumerateArray().Select(item => item.GetString());
        Assert.Contains("GEOTAG_FAR", signals);
    }

    private static async Task<byte[]> StoredBytesAsync(ProviderApiTestHost host, string objectKey)
    {
        var storage = host.Auth.Services.GetRequiredService<FakeObjectStorage>();
        await using var content = await storage.OpenReadAsync(objectKey, CancellationToken.None);
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy);
        return copy.ToArray();
    }

    private async Task<StoredAsset> AssetAsync(string mediaId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<StoredAsset>("""
            SELECT processing_status AS Status, block_reason AS BlockReason, geotag_band AS GeotagBand,
                   geotag_business_id AS GeotagBusinessId, original_object_key AS ObjectKey,
                   size_bytes AS SizeBytes, content_sha256 AS Sha256, asset::text AS RowText
            FROM media.media_assets asset WHERE id = @id
            """, new { id = Guid.Parse(mediaId) });
    }

    /// <summary>
    /// The columns of media.media_assets of a type a point could be written in: a number with a fraction, a spatial
    /// type, JSON or an array (security review ST-052 Q3). Its text columns are enums and the object key.
    /// </summary>
    private async Task<IReadOnlyList<string>> ColumnsThatCouldHoldAPointAsync()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var columns = await connection.QueryAsync<string>("""
            SELECT column_name FROM information_schema.columns
            WHERE table_schema = 'media' AND table_name = 'media_assets'
              AND (data_type IN ('numeric', 'real', 'double precision', 'json', 'jsonb', 'point', 'ARRAY')
                   OR udt_name IN ('geography', 'geometry'))
            """);
        return [.. columns];
    }

    private sealed record StoredAsset
    {
        public string Status { get; init; } = "";
        public string? BlockReason { get; init; }
        public string? GeotagBand { get; init; }
        public Guid? GeotagBusinessId { get; init; }
        public string ObjectKey { get; init; } = "";
        public long SizeBytes { get; init; }
        public byte[]? Sha256 { get; init; }
        public string RowText { get; init; } = "";
    }
}
