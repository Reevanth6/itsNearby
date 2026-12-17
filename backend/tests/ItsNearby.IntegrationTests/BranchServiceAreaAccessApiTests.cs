using System.Net;
using Dapper;
using ItsNearby.Modules.Provider;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 3: who may set a branch's service areas and at which version (API-04.2, API-01.3; design §15.1,
/// security review ST-051 S-5), the races the branch lock closes or the SQL refuses (CS-48), and a radius following its
/// anchor (§15.2).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchServiceAreaAccessApiTests(PostgresFixture database) : BranchServiceAreaTestBase(database)
{
    [Fact]
    public async Task A_radius_follows_its_shop_when_the_shop_moves()
    {
        // Design §15.2: the patch that moves the anchor moves the radius in the same transaction.
        var (host, owner, branch) = await HybridAsync();
        await using var _ = host;
        await SetAsync(host, owner, branch, Areas(Radius(3)));
        branch = await ReadAsync(host, owner, branch.GetProperty("id").GetGuid());
        Geocoder.Answer = TwoKilometresNorth;

        await PatchedAsync(host, owner, branch, new { publicLocation = Gps(TwoKilometresNorth) });

        var centre = await RadiusCentreAsync(branch);
        Assert.Equal(TwoKilometresNorth, (Math.Round(centre.Lat, 6), Math.Round(centre.Lon, 6)));
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        Assert.True(await connection.ExecuteScalarAsync<bool>("""
            SELECT ST_Covers(coverage, ST_SetSRID(ST_MakePoint(@Lon, @Lat), 4326)::geography)
              AND NOT ST_Covers(coverage, ST_SetSRID(ST_MakePoint(@Lon, @SouthLat), 4326)::geography)
            FROM provider.service_areas WHERE branch_id = @id
            """, new
        {
            TwoKilometresNorth.Lat, TwoKilometresNorth.Lon, SouthLat = AtTheShop.Lat - 0.0135,
            id = branch.GetProperty("id").GetGuid()
        }));
    }

    [Fact]
    public async Task A_radius_follows_a_service_area_providers_new_locality_and_stays_when_nothing_moves()
    {
        var (host, owner, branch) = await ServiceProviderAsync();
        await using var _ = host;
        await SetAsync(host, owner, branch, Areas(Radius(2)));
        branch = await ReadAsync(host, owner, branch.GetProperty("id").GetGuid());
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var areaVersion = "SELECT version FROM provider.service_areas WHERE branch_id = @id";
        var id = new { id = branch.GetProperty("id").GetGuid() };

        branch = await PatchedAsync(host, owner, branch, new { name = "Ravi Plumbers" });
        var versionAfterRename = await connection.ExecuteScalarAsync<int>(areaVersion, id);
        await PatchedAsync(host, owner, branch, new { localityId = Jayanagar });

        Assert.Equal(1, versionAfterRename);
        var centre = await RadiusCentreAsync(branch);
        var jayanagar = await connection.QuerySingleAsync<(double, double)>("""
            SELECT ST_Y(centroid::geometry), ST_X(centroid::geometry)
            FROM taxonomy.localities WHERE id = @Jayanagar::uuid
            """, new { Jayanagar });
        Assert.Equal(jayanagar, (centre.Lat, centre.Lon));
        Assert.Equal(2, await connection.ExecuteScalarAsync<int>(areaVersion, id));
    }

    [Fact]
    public async Task Without_if_match_or_with_an_old_version_nothing_changes()
    {
        // API-01.3: 428 without If-Match, 412 when stale.
        var (host, owner, branch) = await HybridAsync();
        await using var _ = host;
        var path = $"{Branches}/{branch.GetProperty("id").GetString()}/service-areas";

        var withoutVersion = await host.SendAsync(HttpMethod.Put, path, owner, Areas(Radius(3)));
        await SetAsync(host, owner, branch, Areas(Radius(3)));
        var stale = await PutAsync(host, owner, branch, "service-areas", Areas(Radius(4)));

        await AssertProblemAsync(withoutVersion, HttpStatusCode.PreconditionRequired, "precondition_required");
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "version_conflict");
        Assert.Equal(3000, (await RadiusCentreAsync(branch)).RadiusM);
    }

    [Fact]
    public async Task Nobody_else_learns_the_branch_exists_even_from_a_bad_request()
    {
        // API-04.2, security review ST-051 S-5: a stranger, a sibling's manager and the branch's own catalog editor
        // (03 §4.5: no branch.profile.edit) get 404 for any body, before it is checked.
        var host = Host();
        await using var _ = host;
        var owner = await host.SignInAsync();
        var stranger = await host.SignInAsync();
        var manager = await host.SignInAsUserAsync();
        var editor = await host.SignInAsUserAsync();
        var businessId = await host.CreateDraftAsync(owner);
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner, ServiceArea(businessId, Home())));
        var sibling = await CreatedAsync(await host.PostAsync(Branches, owner, ServiceArea(businessId, Home())));
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", businessId, sibling.GetProperty("id").GetGuid());
        await GrantAsync(editor.UserId, "CATALOG_EDITOR", businessId, branch.GetProperty("id").GetGuid());

        var answers = new[]
        {
            await PutAsync(host, stranger, branch, "service-areas", Areas(Radius(3))),
            await PutAsync(host, stranger, branch, "service-areas", Areas(Radius(300))),
            await PutAsync(host, manager.Token, branch, "service-areas", Areas(Radius(3))),
            await PutAsync(host, editor.Token, branch, "service-areas", Areas(Radius(3))),
            await host.SendAsync(HttpMethod.Put, $"{Branches}/{Guid.NewGuid()}/service-areas", owner,
                Areas(Radius(3)), new Dictionary<string, string> { ["If-Match"] = "\"1\"" })
        };
        var managersOwn = await PutAsync(host, manager.Token, sibling, "service-areas", Areas(Radius(3)));

        foreach (var answer in answers) await AssertProblemAsync(answer, HttpStatusCode.NotFound, "not_found");
        Assert.Equal(HttpStatusCode.OK, managersOwn.StatusCode);
    }

    [Fact]
    public async Task Two_saves_at_one_version_change_the_set_once()
    {
        // CS-48: the branch row is locked before its version is compared. The test holds the business row so the
        // saves wait at the same point and then go together.
        var (host, owner, branch) = await HybridAsync();
        await using var _ = host;
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("SELECT 1 FROM provider.businesses WHERE id = @id FOR UPDATE",
            new { id = branch.GetProperty("businessId").GetGuid() }, holding);

        var saves = Enumerable.Range(1, 3)
            .Select(km => PutAsync(host, owner, branch, "service-areas", Areas(Radius(km + 1)))).ToList();
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, holder.ProcessID, 3));
        await holding.CommitAsync();
        var answers = await Task.WhenAll(saves);

        Assert.Single(answers, answer => answer.StatusCode == HttpStatusCode.OK);
        Assert.Equal(2, answers.Count(answer => answer.StatusCode == HttpStatusCode.PreconditionFailed));
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT count(*)::int FROM provider.service_areas WHERE branch_id = @id",
            new { id = branch.GetProperty("id").GetGuid() }));
    }

    [Fact]
    public async Task A_boundary_cleared_after_the_check_is_refused_not_stored()
    {
        // Architect review of slice 3: the boundary check runs before the transaction. A boundary cleared in between
        // leaves the clip with no shape; the SQL calls that outside, so the save is a 422, not a 500.
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var isUnmapped = await connection.ExecuteScalarAsync<bool>(
            "SELECT boundary IS NULL FROM taxonomy.localities WHERE id = @id::uuid",
            new { id = ProfileSeed.Koramangala });
        Assert.True(isUnmapped, "The test needs a seeded locality without a boundary (DEC-014).");
        await using var transaction = await connection.BeginTransactionAsync();
        var write = new BranchWrite(connection, transaction, Guid.NewGuid(), Guid.NewGuid());
        var branch = new BranchRow
        {
            Name = "Home plumbing",
            LocationType = LocationTypes.ServiceAreaOnly,
            Status = BranchStatuses.Draft
        };
        var unmapped = new PlannedLocalities([Guid.Parse(ProfileSeed.Koramangala)]);

        var measured = await ServiceAreaWrites.MeasureAsync(write, branch, unmapped, new ServiceAreaOptions(),
            CancellationToken.None);

        Assert.Equal(ProviderErrors.CoverageOutsideServiceRegion, measured.Error);
    }
}
