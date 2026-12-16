using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dapper;
using ItsNearby.Modules.Provider;
using Microsoft.Extensions.DependencyInjection;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 1: branch requests and a service-area provider's private address (API-40.6, API-40.7, API-01.3, LOC-05,
/// DB-02.1, DEC-032; security review ST-051 S-3, S-6).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BranchApiTests(PostgresFixture database) : BranchApiTestBase(database)
{
    [Fact]
    public async Task Bad_requests_are_refused_before_anything_is_written()
    {
        await using var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);

        var withPoint = await host.PostAsync(Branches, owner, Storefront(businessId,
            new { addressText = "12, 80 Feet Road", source = "GEOCODED_ADDRESS", lat = 12.9, lon = 77.6 }));
        var unknownLocality = await host.PostAsync(Branches, owner, new
        {
            businessId,
            name = "Meera Tailoring",
            locationType = "STOREFRONT",
            publicLocation = Gps(AtTheShop),
            localityId = Guid.NewGuid(),
            pincode = "560034"
        });
        var withPhone = await host.PostAsync(Branches, owner, Storefront(businessId, Gps(AtTheShop),
            name: "Meera Tailoring 98450 12345"));
        var publicServiceArea = await host.PostAsync(Branches, owner, new
        {
            businessId,
            name = "Ravi Plumbing",
            locationType = "SERVICE_AREA_ONLY",
            publicLocation = Gps(AtTheShop),
            localityId = Koramangala
        });
        var withoutBusiness = await host.PostAsync(Branches, owner,
            new { name = "Ravi Plumbing", locationType = "SERVICE_AREA_ONLY", privateAddress = Home() });

        await AssertProblemAsync(withPoint, HttpStatusCode.BadRequest, "validation_failed");
        await AssertProblemAsync(unknownLocality, HttpStatusCode.BadRequest, "validation_failed");
        await AssertProblemAsync(withPhone, HttpStatusCode.UnprocessableEntity, "contact_details_not_allowed");
        await AssertProblemAsync(publicServiceArea, HttpStatusCode.BadRequest, "public_location_not_allowed");
        await AssertProblemAsync(withoutBusiness, HttpStatusCode.BadRequest, "validation_failed");
        Assert.Empty(Geocoder.Texts);
    }

    [Fact]
    public async Task A_create_needs_an_idempotency_key()
    {
        await using var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);

        var response = await host.SendAsync(HttpMethod.Post, Branches, owner, Storefront(businessId, Gps(AtTheShop)));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_service_area_providers_address_is_sealed_and_shown_only_to_those_who_edit_the_branch()
    {
        // LOC-05, DB-02.1, security review ST-051 S-3.
        await using var host = Host();
        var owner = await host.SignInAsync();
        var stranger = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);

        var branch = await CreatedAsync(await host.PostAsync(Branches, owner,
            ServiceArea(businessId, Home(12.9352, 77.6245))));
        var id = branch.GetProperty("id").GetString();
        var read = await ProviderApiTestHost.JsonAsync(await host.SendAsync(HttpMethod.Get, $"{Branches}/{id}", owner));
        var theirs = await host.SendAsync(HttpMethod.Get, $"{Branches}/{id}", stranger);

        foreach (var answer in new[] { branch, read })
        {
            var address = answer.GetProperty("privateAddress");
            Assert.Equal("4, 2nd Cross", address.GetProperty("line1").GetString());
            Assert.Equal("Near the temple", address.GetProperty("landmark").GetString());
            Assert.Equal((12.9352, 77.6245), PointOf(address));
            Assert.Equal(JsonValueKind.Null, answer.GetProperty("publicLocation").ValueKind);
            Assert.Equal(JsonValueKind.Null, answer.GetProperty("pincode").ValueKind);
        }
        Assert.Equal(HttpStatusCode.NotFound, theirs.StatusCode);
        Assert.Empty(Geocoder.Texts);

        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var stored = await connection.QuerySingleAsync<(byte[] Address, byte[] Point)>("""
            SELECT address_ciphertext, point_ciphertext FROM provider.branch_private_addresses
            WHERE branch_id = @id::uuid
            """, new { id });
        Assert.DoesNotContain("2nd Cross", Encoding.UTF8.GetString(stored.Address), StringComparison.Ordinal);
        Assert.DoesNotContain("12.93", Encoding.UTF8.GetString(stored.Point), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("address_ciphertext")]
    [InlineData("point_ciphertext")]
    public async Task A_sealed_column_copied_to_another_branch_does_not_open(string column)
    {
        // Security review ST-051 S-3: each column's associated data names the branch, so one column copied alone
        // fails while the other still opens.
        await using var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        var target = (await CreatedAsync(await host.PostAsync(Branches, owner, ServiceArea(businessId,
            Home(12.9352, 77.6245))))).GetProperty("id").GetGuid();
        var source = (await CreatedAsync(await host.PostAsync(Branches, owner, ServiceArea(businessId,
            Home(12.9360, 77.6250))))).GetProperty("id").GetGuid();
        var privateAddresses = host.Auth.Services.GetRequiredService<PrivateAddresses>();
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        Assert.NotNull(await privateAddresses.ReadAsync(connection, target, CancellationToken.None));

        await connection.ExecuteAsync($"""
            UPDATE provider.branch_private_addresses target
            SET {column} = source.{column}
            FROM provider.branch_private_addresses source
            WHERE target.branch_id = @target AND source.branch_id = @source
            """, new { target, source });

        await Assert.ThrowsAnyAsync<CryptographicException>(() =>
            privateAddresses.ReadAsync(connection, target, CancellationToken.None));
    }

    [Fact]
    public async Task A_service_area_providers_point_finds_its_locality_inside_bengaluru_only()
    {
        await using var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);

        var found = await CreatedAsync(await host.PostAsync(Branches, owner,
            ServiceArea(businessId, Home(12.9352, 77.6245), localityId: null)));
        var outside = await host.PostAsync(Branches, owner,
            ServiceArea(businessId, Home(Mumbai.Lat, Mumbai.Lon), localityId: null));

        Assert.Equal(Koramangala, found.GetProperty("localityId").GetString());
        await AssertProblemAsync(outside, HttpStatusCode.UnprocessableEntity, "coverage_outside_service_region");
    }

    [Fact]
    public async Task A_patch_changes_what_it_names_at_the_version_read()
    {
        // API-40.7, API-01.3: If-Match is required (428) and must be current (412).
        await using var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        Geocoder.Answer = (12.9352, 77.6245);
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner, Storefront(businessId, Gps(AtTheShop))));
        var path = $"{Branches}/{branch.GetProperty("id").GetString()}";

        var patched = await PatchedAsync(host, owner, branch, new { name = "Meera Tailors", nameKn = "ಮೀರಾ" });
        var withoutVersion = await host.SendAsync(HttpMethod.Patch, path, owner, new { name = "Meera" });
        var stale = await PatchAsync(host, owner, branch, new { name = "Meera Tailoring" });
        var typeChange = await PatchAsync(host, owner, patched, new { locationType = "SERVICE_AREA_ONLY" });

        Assert.Equal("Meera Tailors", patched.GetProperty("name").GetString());
        Assert.Equal("ಮೀರಾ", patched.GetProperty("nameKn").GetString());
        Assert.Equal(AtTheShop, PointOf(patched.GetProperty("publicLocation")));
        Assert.True(patched.GetProperty("version").GetInt32() > branch.GetProperty("version").GetInt32());
        await AssertProblemAsync(withoutVersion, HttpStatusCode.PreconditionRequired, "precondition_required");
        await AssertProblemAsync(stale, HttpStatusCode.PreconditionFailed, "version_conflict");
        await AssertProblemAsync(typeChange, HttpStatusCode.BadRequest, "validation_failed");
    }

    [Fact]
    public async Task A_branch_with_no_private_address_reads_none()
    {
        await using var host = Host();
        var privateAddresses = host.Auth.Services.GetRequiredService<PrivateAddresses>();
        await using var connection = await Database.DataSource.OpenConnectionAsync();

        Assert.Null(await privateAddresses.ReadAsync(connection, Guid.NewGuid(), CancellationToken.None));
    }

    [Fact]
    public async Task A_service_area_patch_replaces_the_private_address()
    {
        await using var host = Host();
        var owner = await host.SignInAsync();
        var businessId = await host.CreateDraftAsync(owner);
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner, ServiceArea(businessId, Home())));

        var patched = await PatchedAsync(host, owner, branch, new
        {
            privateAddress = new { line1 = "9, 5th Main", pincode = "560095" }
        });
        var renamed = await PatchedAsync(host, owner, patched, new { name = "Ravi Plumbers" });

        Assert.Equal("9, 5th Main", patched.GetProperty("privateAddress").GetProperty("line1").GetString());
        Assert.Equal(JsonValueKind.Null, patched.GetProperty("privateAddress").GetProperty("landmark").ValueKind);
        Assert.Equal("9, 5th Main", renamed.GetProperty("privateAddress").GetProperty("line1").GetString());
    }
}
