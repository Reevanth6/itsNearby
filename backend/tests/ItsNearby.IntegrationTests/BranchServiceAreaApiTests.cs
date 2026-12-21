using System.Net;
using System.Text.Json;
using Dapper;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 3: a branch's service areas (API-40.8; 01 §4.4, DB-02.2, DB-02.3, LOC-05, 07 SQ-8; design §15.2;
/// security review ST-051 S-4): what each kind covers, how it is clipped and measured, and what is refused.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchServiceAreaApiTests(PostgresFixture database) : BranchServiceAreaTestBase(database)
{
    [Fact]
    public async Task A_hybrids_radius_is_drawn_around_its_shop_and_read_back_without_a_centre()
    {
        // DB-02.2, LOC-05, ADR-13: the owner reads kind, distance and locality; never a centre or a shape.
        var (host, owner, branch) = await HybridAsync();
        await using var _ = host;

        var response = await PutAsync(host, owner, branch, "service-areas", Areas(Radius(3)));
        var areas = await ProviderApiTestHost.JsonAsync(response);
        var read = await ReadAsync(host, owner, branch.GetProperty("id").GetGuid());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var version = branch.GetProperty("version").GetInt32() + 1;
        Assert.Equal((version, $"\"{version}\""), (areas.GetProperty("version").GetInt32(),
            response.Headers.ETag?.Tag));
        var area = Assert.Single(areas.GetProperty("areas").EnumerateArray());
        Assert.Equal(("RADIUS", 3.0, Koramangala), (area.GetProperty("kind").GetString(),
            area.GetProperty("radiusKm").GetDouble(), area.GetProperty("aroundLocalityId").GetString()));
        Assert.Equal(["kind", "radiusKm", "localityIds", "aroundLocalityId", "localities", "aroundLocality"],
            area.EnumerateObject().Select(property => property.Name));
        // ST-053 §33.8 M2: the locality is named, so the editor can say "around Koramangala".
        Assert.Equal((Koramangala, "Koramangala"), (area.GetProperty("aroundLocality").GetProperty("id").GetString(),
            area.GetProperty("aroundLocality").GetProperty("name").GetString()));
        Assert.Equal("Koramangala", read.GetProperty("locality").GetProperty("name").GetString());
        Assert.False(areas.GetProperty("generalizedSummary").GetProperty("trimmed").GetBoolean());
        Assert.InRange(areas.GetProperty("generalizedSummary").GetProperty("areaKm2").GetDouble(), 27.5, 28.5);
        Assert.Equal(area.GetRawText(), Assert.Single(read.GetProperty("serviceAreas").EnumerateArray()).GetRawText());
        Assert.Equal(version, read.GetProperty("version").GetInt32());
        var centre = await RadiusCentreAsync(branch);
        Assert.Equal((AtTheShop.Lat, AtTheShop.Lon, 3000), (Math.Round(centre.Lat, 6), Math.Round(centre.Lon, 6),
            centre.RadiusM));
    }

    [Fact]
    public async Task A_service_area_providers_radius_is_drawn_around_its_locality_never_its_home()
    {
        // Design §15.2, LOC-05: the private point never becomes a public centre.
        var host = Host();
        await using var _ = host;
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner,
            ServiceArea(businessId, Home(12.9400, 77.6300))));

        await SetAsync(host, owner, branch, Areas(Radius(2)));

        var centre = await RadiusCentreAsync(branch);
        Assert.Equal(KoramangalaCentre, (Math.Round(centre.Lat, 4), Math.Round(centre.Lon, 4)));
    }

    [Fact]
    public async Task A_radius_across_the_service_regions_edge_is_trimmed_to_it()
    {
        // DB-02.3: coverage stops at Bengaluru's edge, and the owner is told.
        var (host, owner, branch) = await HybridAsync();
        await using var _ = host;
        await using (var connection = await Database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync("""
                UPDATE provider.branches SET public_point = ST_SetSRID(ST_MakePoint(@Lon, @Lat), 4326)::geography
                WHERE id = @id
                """, new { NearTheWesternEdge.Lat, NearTheWesternEdge.Lon, id = branch.GetProperty("id").GetGuid() });
        branch = await ReadAsync(host, owner, branch.GetProperty("id").GetGuid());

        var areas = await SetAsync(host, owner, branch, Areas(Radius(3)));

        Assert.True(areas.GetProperty("generalizedSummary").GetProperty("trimmed").GetBoolean());
        Assert.InRange(areas.GetProperty("generalizedSummary").GetProperty("areaKm2").GetDouble(), 1, 27);
    }

    [Fact]
    public async Task An_area_wholly_outside_bengaluru_is_refused()
    {
        var (host, owner, branch) = await HybridAsync();
        await using var _ = host;

        var response = await PutAsync(host, owner, branch, "service-areas", Areas(Square(Mumbai, 5)));

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "coverage_outside_service_region");
    }

    [Fact]
    public async Task A_polygon_across_the_edge_is_trimmed_and_measured_inside_it()
    {
        var (host, owner, branch) = await HybridAsync();
        await using var _ = host;

        var areas = await SetAsync(host, owner, branch, Areas(Square((12.955, 77.38), 6)));

        Assert.True(areas.GetProperty("generalizedSummary").GetProperty("trimmed").GetBoolean());
        Assert.InRange(areas.GetProperty("generalizedSummary").GetProperty("areaKm2").GetDouble(), 1, 35);
        Assert.Equal(JsonValueKind.Null,
            Assert.Single(areas.GetProperty("areas").EnumerateArray()).GetProperty("aroundLocalityId").ValueKind);
    }

    [Theory]
    [InlineData(3.3, false)]
    [InlineData(3.7, true)]
    public async Task A_service_area_providers_polygon_covers_at_least_12_km2(double sideKm, bool isAllowed)
    {
        // Security review ST-051 S-4: 3.3 km squared is about 10.9 km², 3.7 km squared about 13.7.
        var (host, owner, branch) = await ServiceProviderAsync();
        await using var _ = host;

        var response = await PutAsync(host, owner, branch, "service-areas",
            Areas(Square(KoramangalaCentre, sideKm)));

        if (isAllowed)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.InRange((await ProviderApiTestHost.JsonAsync(response)).GetProperty("generalizedSummary")
                .GetProperty("areaKm2").GetDouble(), 13, 14.5);
        }
        else
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
            var problem = await ProviderApiTestHost.JsonAsync(response);
            Assert.Equal("service_area_too_small", problem.GetProperty("code").GetString());
            Assert.Contains("12 km²", problem.GetProperty("detail").GetString());
        }
    }

    [Fact]
    public async Task A_hybrids_small_polygon_is_allowed()
    {
        // S-4's floor hides a home; a hybrid's shop is public already.
        var (host, owner, branch) = await HybridAsync();
        await using var _ = host;

        await SetAsync(host, owner, branch, Areas(Square(KoramangalaCentre, 1)));
    }

    [Fact]
    public async Task A_polygon_whose_rings_cross_is_refused()
    {
        var (host, owner, branch) = await HybridAsync();
        await using var _ = host;
        double[][] bowTie = [[77.62, 12.93], [77.65, 12.96], [77.65, 12.93], [77.62, 12.96], [77.62, 12.93]];

        var response = await PutAsync(host, owner, branch, "service-areas", Areas(new
        {
            kind = "POLYGON", polygon = new { type = "Polygon", coordinates = new[] { bowTie } }
        }));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "validation_failed");
    }

    [Fact]
    public async Task A_storefront_or_a_client_centre_is_refused()
    {
        // Design §15.2; security review ST-051 S-4: a centre the client sends is refused, not ignored.
        var host = Host();
        await using var _ = host;
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        Geocoder.Answer = AtTheShop;
        var shop = await CreatedAsync(await host.PostAsync(Branches, owner, Storefront(businessId, Gps(AtTheShop))));
        var plumber = await CreatedAsync(await host.PostAsync(Branches, owner, ServiceArea(businessId, Home())));

        var storefront = await PutAsync(host, owner, shop, "service-areas", Areas(Radius(3)));
        var centred = await PutAsync(host, owner, plumber, "service-areas",
            Areas(new { kind = "RADIUS", radiusKm = 3, center = new { lat = 12.94, lon = 77.63 } }));

        await AssertProblemAsync(storefront, HttpStatusCode.BadRequest, "validation_failed");
        await AssertProblemAsync(centred, HttpStatusCode.BadRequest, "validation_failed");
    }

    [Fact]
    public async Task Localities_must_exist_and_have_a_mapped_boundary()
    {
        // 07 SQ-8: no seeded locality has a boundary yet (DEC-014), so the owner is told to use a distance.
        var (host, owner, branch) = await ServiceProviderAsync();
        await using var _ = host;

        var unknown = await PutAsync(host, owner, branch, "service-areas",
            Areas(new { kind = "LOCALITIES", localityIds = new[] { Koramangala, Guid.NewGuid().ToString() } }));
        var unmapped = await PutAsync(host, owner, branch, "service-areas",
            Areas(new { kind = "LOCALITIES", localityIds = new[] { Koramangala } }));

        await AssertProblemAsync(unknown, HttpStatusCode.BadRequest, "validation_failed");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, unmapped.StatusCode);
        var problem = await ProviderApiTestHost.JsonAsync(unmapped);
        Assert.Equal("locality_boundary_missing", problem.GetProperty("code").GetString());
        Assert.StartsWith("Koramangala can't be used", problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task A_locality_with_a_boundary_covers_it()
    {
        // The boundary is set for this test only: the collection runs one test at a time.
        var (host, owner, branch) = await ServiceProviderAsync();
        await using var _ = host;
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            UPDATE taxonomy.localities
            SET boundary = ST_Multi(ST_Buffer(centroid::geometry, 0.02))::geography WHERE id = @Koramangala::uuid
            """, new { Koramangala });
        try
        {
            var areas = await SetAsync(host, owner, branch,
                Areas(new { kind = "LOCALITIES", localityIds = new[] { Koramangala } }));

            var area = Assert.Single(areas.GetProperty("areas").EnumerateArray());
            Assert.Equal(Koramangala, Assert.Single(area.GetProperty("localityIds").EnumerateArray()).GetString());
            Assert.Equal(JsonValueKind.Null, area.GetProperty("radiusKm").ValueKind);
            Assert.InRange(areas.GetProperty("generalizedSummary").GetProperty("areaKm2").GetDouble(), 10, 20);
        }
        finally
        {
            await connection.ExecuteAsync(
                "UPDATE taxonomy.localities SET boundary = NULL WHERE id = @Koramangala::uuid",
                new { Koramangala });
        }
    }

    [Fact]
    public async Task A_new_set_replaces_the_old_and_overlaps_count_once()
    {
        var (host, owner, branch) = await HybridAsync();
        await using var _ = host;
        var first = await SetAsync(host, owner, branch, Areas(Radius(5)));
        branch = await ReadAsync(host, owner, branch.GetProperty("id").GetGuid());

        // Read back by kind (radius, localities, polygon), not in the order sent: ids are ordered only to the ms.
        var second = await SetAsync(host, owner, branch, Areas(Square(AtTheShop, 1), Radius(2)));

        Assert.Equal(first.GetProperty("version").GetInt32() + 1, second.GetProperty("version").GetInt32());
        Assert.Equal(["RADIUS", "POLYGON"], second.GetProperty("areas").EnumerateArray()
            .Select(area => area.GetProperty("kind").GetString()));
        // A 1 km square inside a 2 km radius: the union is the radius alone, about 12.5 km².
        Assert.InRange(second.GetProperty("generalizedSummary").GetProperty("areaKm2").GetDouble(), 12, 13);
    }
}
