using System.Net;
using System.Text.Json;
using Dapper;
using static ItsNearby.IntegrationTests.JsonScan;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-041, ADR-12, API-21.0 on API-21.1: a branch's public contacts and Directions for a caller who meets the default
/// policy (a live session and the required consents, DEC-006); the guest variant for everyone else, with no contact
/// value anywhere in the answer (security review ST-041 S-1). Contacts don't depend on the clock, so the host keeps
/// real time and its access tokens stay valid.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ProfileContactTests(PostgresFixture database) : IAsyncLifetime
{
    public Task InitializeAsync() => WriteAsync(database.DataSource);

    public Task DisposeAsync() => DeleteAsync(database.DataSource);

    [Fact]
    public async Task A_signed_in_caller_sees_the_public_contacts_and_directions_to_a_storefront()
    {
        await using var host = new AuthTestHost(database);
        var token = AuthTestHost.AccessTokenOf(await host.SignInWithConsentsAsync(AuthTestHost.NewPhone()));

        var profile = await ProfileAsync(host, Storefront, token);

        // The private phone is left out; the view's order: kind, then primary first.
        Assert.Equal([("EMAIL", "shop@sharma.example", true), ("PHONE", "+919876543210", true)],
            ContactsOf(profile));
        Assert.Equal(("AVAILABLE", true), (profile.GetProperty("contactAccess").GetString(),
            profile.GetProperty("directionsAvailable").GetBoolean()));
        Assert.DoesNotContain(StringValuesOf(profile), value => value.Contains("+919812345678"));
    }

    [Fact]
    public async Task A_contact_holds_its_kind_value_and_whether_it_is_primary_only()
    {
        // S-1: the signed-in variant is an allowlist too.
        await using var host = new AuthTestHost(database);
        var token = AuthTestHost.AccessTokenOf(await host.SignInWithConsentsAsync(AuthTestHost.NewPhone()));

        var profile = await ProfileAsync(host, Storefront, token);

        Assert.All(profile.GetProperty("contacts").EnumerateArray(), contact =>
            Assert.Equal(["isPrimary", "kind", "value"],
                contact.EnumerateObject().Select(field => field.Name).Order()));
    }

    [Fact]
    public async Task A_service_area_provider_shows_its_contacts_but_never_directions()
    {
        // LOC-05, ADR-12: Call stays, Directions never; still no point or address.
        await using var host = new AuthTestHost(database);
        var token = AuthTestHost.AccessTokenOf(await host.SignInWithConsentsAsync(AuthTestHost.NewPhone()));

        var profile = await ProfileAsync(host, ServiceAreaOnly, token);

        Assert.Equal([("WHATSAPP", "+919876500000", true)], ContactsOf(profile));
        Assert.False(profile.GetProperty("hasPhone").GetBoolean());
        Assert.Equal(("AVAILABLE", false), (profile.GetProperty("contactAccess").GetString(),
            profile.GetProperty("directionsAvailable").GetBoolean()));
        Assert.False(profile.TryGetProperty("publicLocation", out _));
    }

    [Fact]
    public async Task A_private_number_is_no_number_to_sign_in_for()
    {
        // BUG-035: the storefront's other phone is private, and no caller is ever given it.
        await using var host = new AuthTestHost(database);
        await using (var connection = await database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync("""
                UPDATE provider.branch_contacts SET is_public = false WHERE branch_id = @id::uuid AND kind = 'PHONE'
                """, new { id = Storefront });

        Assert.False((await ProfileAsync(host, Storefront, null)).GetProperty("hasPhone").GetBoolean());
    }

    [Fact]
    public async Task A_closed_business_keeps_its_contacts_and_directions()
    {
        // DEC-034 (owner): contacts follow the caller and the location type, whatever the operational status.
        await using var host = new AuthTestHost(database);
        var token = AuthTestHost.AccessTokenOf(await host.SignInWithConsentsAsync(AuthTestHost.NewPhone()));

        var profile = await ProfileAsync(host, BranchOfClosed, token);

        Assert.Equal(("TEMPORARILY_CLOSED", "AVAILABLE", true), (profile.GetProperty("operationalStatus").GetString(),
            profile.GetProperty("contactAccess").GetString(), profile.GetProperty("directionsAvailable").GetBoolean()));
    }

    [Fact]
    public async Task A_guest_an_unconsented_user_a_signed_out_session_and_a_bad_token_get_the_guest_variant()
    {
        // ADR-12, API-21.0, DEC-006: no contact value anywhere in any of their answers.
        await using var host = new AuthTestHost(database);
        var withoutConsents = AuthTestHost.AccessTokenOf(await host.SignInAsync(AuthTestHost.NewPhone()));
        var signedOut = await host.SignInWithConsentsAsync(AuthTestHost.NewPhone());
        var signedOutToken = AuthTestHost.AccessTokenOf(signedOut);
        Assert.Equal(HttpStatusCode.NoContent, (await host.LogoutAsync(signedOutToken,
            new { refreshToken = AuthTestHost.RefreshTokenOf(signedOut) })).StatusCode);

        foreach (var token in new[] { null, withoutConsents, signedOutToken, "not-a-token" })
        {
            var profile = await ProfileAsync(host, Storefront, token);

            Assert.Empty(profile.GetProperty("contacts").EnumerateArray());
            Assert.Equal(("SIGN_IN_REQUIRED", false), (profile.GetProperty("contactAccess").GetString(),
                profile.GetProperty("directionsAvailable").GetBoolean()));
            // BUG-035: that there is a number to sign in for, never which.
            Assert.True(profile.GetProperty("hasPhone").GetBoolean());
            Assert.DoesNotContain(StringValuesOf(profile), value => ContactValues.Any(value.Contains));
        }
    }

    private static async Task<JsonElement> ProfileAsync(AuthTestHost host, string branchId, string? token)
    {
        var response = await host.SendSignedInAsync(HttpMethod.Get, $"/v1/branches/{branchId}", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        return await AuthTestHost.ReadJsonAsync(response);
    }

    private static List<(string?, string?, bool)> ContactsOf(JsonElement profile) =>
        profile.GetProperty("contacts").EnumerateArray().Select(contact => (contact.GetProperty("kind").GetString(),
            contact.GetProperty("value").GetString(), contact.GetProperty("isPrimary").GetBoolean())).ToList();
}
