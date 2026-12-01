using System.Net;
using System.Text.Json;
using Dapper;
using Npgsql;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-011 consents: API-10.9, ID-02.0 (18+, Terms, Privacy before an account is usable), LEG-02, LEG-04 (versioned
/// consent, re-consent after a policy change), 05 §4 (consent records keep time, version and channel).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AccountConsentTests(PostgresFixture database)
{
    private const string Version = "draft-2026-11"; // appsettings.json Identity:Privacy

    [Fact]
    public async Task A_new_user_is_missing_the_three_required_consents_and_sees_the_versions_to_accept()
    {
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());

        var consents = await AuthTestHost.ReadJsonAsync(await GetConsentsAsync(host, signedIn));

        Assert.Equal(0, consents.GetProperty("consents").GetArrayLength());
        Assert.Equal(["TERMS", "PRIVACY", "AGE_18_PLUS"], Strings(consents.GetProperty("missing")));
        var versions = consents.GetProperty("currentVersions");
        Assert.Equal(10, versions.EnumerateObject().Count());
        Assert.Equal(Version, versions.GetProperty("AGE_18_PLUS").GetString());
        Assert.Equal(Version, versions.GetProperty("MARKETING").GetString());
    }

    [Fact]
    public async Task Accepting_terms_privacy_and_18_plus_completes_the_account_and_records_the_channel()
    {
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone()); // signs in as ANDROID

        var response = await PutConsentsAsync(host, signedIn,
            Consent("TERMS", true), Consent("PRIVACY", true), Consent("AGE_18_PLUS", true));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var consents = await AuthTestHost.ReadJsonAsync(response);
        Assert.Equal(0, consents.GetProperty("missing").GetArrayLength());
        var terms = consents.GetProperty("consents").EnumerateArray()
            .Single(consent => consent.GetProperty("type").GetString() == "TERMS");
        Assert.True(terms.GetProperty("granted").GetBoolean());
        Assert.True(terms.GetProperty("isCurrentVersion").GetBoolean());
        // Postgres keeps microseconds; the test clock has 100 ns ticks.
        var recordedAt = terms.GetProperty("recordedAt").GetDateTimeOffset();
        Assert.True((recordedAt - host.Clock.UtcNow).Duration() < TimeSpan.FromMilliseconds(1));
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var sources = await connection.QueryAsync<string>(
            "SELECT DISTINCT source FROM identity.consents WHERE user_id = @userId",
            new { userId = UserIdOf(signedIn) });
        Assert.Equal(["ANDROID"], sources);
    }

    [Fact]
    public async Task Declining_18_plus_leaves_it_missing()
    {
        // LEG-02: under-18s stay guests.
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());

        var consents = await AuthTestHost.ReadJsonAsync(await PutConsentsAsync(host, signedIn,
            Consent("TERMS", true), Consent("PRIVACY", true), Consent("AGE_18_PLUS", false)));

        Assert.Equal(["AGE_18_PLUS"], Strings(consents.GetProperty("missing")));
    }

    [Fact]
    public async Task The_latest_decision_wins_and_every_decision_is_kept()
    {
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        await PutConsentsAsync(host, signedIn, Consent("MARKETING", true));
        host.Clock.Advance(TimeSpan.FromMinutes(1));

        var consents = await AuthTestHost.ReadJsonAsync(
            await PutConsentsAsync(host, signedIn, Consent("MARKETING", false)));

        var marketing = Assert.Single(consents.GetProperty("consents").EnumerateArray());
        Assert.False(marketing.GetProperty("granted").GetBoolean());
        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Equal(2, await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM identity.consents WHERE user_id = @userId", new { userId = UserIdOf(signedIn) }));
    }

    [Fact]
    public async Task A_new_terms_version_asks_for_terms_and_18_plus_again_but_not_privacy()
    {
        // LEG-04: a material change prompts re-consent at the next sign-in. 18+ is part of the Terms.
        var phone = AuthTestHost.NewPhone();
        await using (var before = new AuthTestHost(database))
        {
            var signedIn = await before.SignInAsync(phone);
            await PutConsentsAsync(before, signedIn,
                Consent("TERMS", true), Consent("PRIVACY", true), Consent("AGE_18_PLUS", true));
        }
        await using var after = new AuthTestHost(database,
            settings: new Dictionary<string, string?> { ["Identity:Privacy:TermsVersion"] = "terms-2027-01" });
        var signedInAgain = await after.SignInAsync(phone);

        var consents = await AuthTestHost.ReadJsonAsync(await GetConsentsAsync(after, signedInAgain));

        Assert.Equal(["TERMS", "AGE_18_PLUS"], Strings(consents.GetProperty("missing")));
        Assert.Equal("terms-2027-01", consents.GetProperty("currentVersions").GetProperty("TERMS").GetString());
        var terms = consents.GetProperty("consents").EnumerateArray()
            .Single(consent => consent.GetProperty("type").GetString() == "TERMS");
        Assert.False(terms.GetProperty("isCurrentVersion").GetBoolean());
    }

    public static TheoryData<string> InvalidBodies => new()
    {
        """{}""",
        """{"consents":[]}""",
        """{"consents":[null]}""",
        """{"consents":[{"type":"NEWSLETTER","granted":true,"policyVersion":"draft-2026-11"}]}""",
        """{"consents":[{"granted":true,"policyVersion":"draft-2026-11"}]}""",
        """{"consents":[{"type":"TERMS","policyVersion":"draft-2026-11"}]}""",
        """{"consents":[{"type":"TERMS","granted":true,"policyVersion":"2020-01"}]}""",
        """{"consents":[{"type":"TERMS","granted":true}]}""",
        """{"consents":[{"type":"TERMS","granted":true,"policyVersion":"draft-2026-11"},""" +
        """{"type":"TERMS","granted":false,"policyVersion":"draft-2026-11"}]}"""
    };

    [Theory]
    [MemberData(nameof(InvalidBodies))]
    public async Task Invalid_consent_records_are_400_and_nothing_is_stored(string body)
    {
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        var request = new HttpRequestMessage(HttpMethod.Put, "/v1/me/consents")
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new("Bearer", AuthTestHost.AccessTokenOf(signedIn));

        var response = await host.Client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await AuthTestHost.ErrorCodeOf(response));
        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM identity.consents WHERE user_id = @userId", new { userId = UserIdOf(signedIn) }));
    }

    [Fact]
    public async Task Consent_records_cannot_be_changed_or_deleted()
    {
        // DB-00.14: append-only evidence of what the user agreed to.
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        await PutConsentsAsync(host, signedIn, Consent("TERMS", true));
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var userId = UserIdOf(signedIn);

        await Assert.ThrowsAsync<PostgresException>(() => connection.ExecuteAsync(
            "UPDATE identity.consents SET granted = false WHERE user_id = @userId", new { userId }));
        await Assert.ThrowsAsync<PostgresException>(() => connection.ExecuteAsync(
            "DELETE FROM identity.consents WHERE user_id = @userId", new { userId }));
    }

    [Fact]
    public async Task A_logged_out_access_token_can_neither_read_nor_record_consents()
    {
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        await host.LogoutAsync(AuthTestHost.AccessTokenOf(signedIn), null);

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetConsentsAsync(host, signedIn)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await PutConsentsAsync(host, signedIn, Consent("TERMS", true))).StatusCode);
    }

    private static object Consent(string type, bool granted) => new { type, granted, policyVersion = Version };

    private static Task<HttpResponseMessage> GetConsentsAsync(AuthTestHost host, JsonElement signedIn) =>
        host.SendSignedInAsync(HttpMethod.Get, "/v1/me/consents", AuthTestHost.AccessTokenOf(signedIn));

    private static Task<HttpResponseMessage> PutConsentsAsync(AuthTestHost host, JsonElement signedIn,
        params object[] consents) =>
        host.SendSignedInAsync(HttpMethod.Put, "/v1/me/consents", AuthTestHost.AccessTokenOf(signedIn),
            new { consents });

    private static Guid UserIdOf(JsonElement signedIn) => signedIn.GetProperty("user").GetProperty("id").GetGuid();

    private static string[] Strings(JsonElement array) =>
        array.EnumerateArray().Select(item => item.GetString()!).ToArray();
}
