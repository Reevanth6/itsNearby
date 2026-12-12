using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// API-30.7 and the recording setting (ENG-02, DEC-020; ST-033) through the API: a signed-in user's searches go to
/// their history, which only they can read, remove and clear; and API-20.2 suggestions with their caching.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SearchHistoryApiTests(PostgresFixture database)
{
    private const string History = "/v1/me/search-history";
    private const string Near = "lat=12.9352&lon=77.6245";

    [Fact]
    public async Task The_history_is_for_signed_in_users_who_have_consented()
    {
        await using var host = Host();
        var withoutConsents = await host.SignInAsync(AuthTestHost.NewPhone());

        var guest = await host.Client.GetAsync(History);
        var notConsented = await host.SendSignedInAsync(HttpMethod.Get, History,
            AuthTestHost.AccessTokenOf(withoutConsents));

        Assert.Equal(HttpStatusCode.Unauthorized, guest.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, notConsented.StatusCode);
        Assert.Equal("consent_required", await AuthTestHost.ErrorCodeOf(notConsented));
    }

    [Fact]
    public async Task A_signed_in_user_without_the_required_consents_searches_with_no_history_and_no_recents()
    {
        // DEC-006, LEG-02 (security review S-1): search is open to guests, so it checks the consent gate itself before
        // keeping a search or suggesting the user's recent ones.
        await using var host = Host();
        var token = await SignedInTokenAsync(host);
        await SearchAsync(host, token, $"/v1/search?q=plumber+in+HSR&{Near}");
        await DecideAdultConsentAsync(host, token, isGranted: false);

        await SearchAsync(host, token, $"/v1/search?q=tap&{Near}");
        var suggestions = await host.SendSignedInAsync(HttpMethod.Get, "/v1/search/suggestions?q=plum", token);
        await DecideAdultConsentAsync(host, token, isGranted: true);

        Assert.Equal(HttpStatusCode.OK, suggestions.StatusCode);
        Assert.Equal("no-store", suggestions.Headers.CacheControl?.ToString());
        Assert.DoesNotContain(SuggestionsOf(await AuthTestHost.ReadJsonAsync(suggestions)),
            suggestion => suggestion.Item2 == "RECENT");
        Assert.Equal(["plumber in HSR"],
            (await EntriesAsync(host, token)).Select(entry => entry.GetProperty("queryText").GetString()));
    }

    [Fact]
    public async Task A_signed_in_users_first_pages_go_to_their_history_newest_first_never_stored_by_caches()
    {
        await using var host = Host();
        var token = await SignedInTokenAsync(host);

        await SearchAsync(host, token, $"/v1/search?q=ceiling+fan&{Near}&radiusKm=5&verifiedOnly=true");
        await SearchAsync(host, token, $"/v1/search?q=plumber&{Near}");
        await SearchAsync(host, null, $"/v1/search?q=guest+search&{Near}");
        var response = await host.SendSignedInAsync(HttpMethod.Get, History, token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var entries = (await AuthTestHost.ReadJsonAsync(response)).GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["plumber", "ceiling fan"], entries.Select(entry => entry.GetProperty("queryText").GetString()));
        var fan = entries[1];
        Assert.Equal("""{"radiusKm":"5","verifiedOnly":"true"}""", fan.GetProperty("filters").GetRawText());
        Assert.Equal("en", fan.GetProperty("locale").GetString());
        Assert.Equal(["filters", "id", "locale", "localityId", "queryText", "searchedAt"],
            fan.EnumerateObject().Select(property => property.Name).Order());
    }

    [Fact]
    public async Task With_one_connection_a_signed_in_users_search_is_still_kept()
    {
        // DEC-025 item 2, CS-45: the session check, the consent check and the write share a connection. One that asked
        // for its own would wait here until the time limit, and while the API is busy so would many searches at once.
        await using var host = Host(("Database:MaxPoolSize", "1"), ("Search:RecordTimeoutMs", "3000"));
        var token = await SignedInTokenAsync(host);

        await SearchAsync(host, token, $"/v1/search?q=plumber&{Near}");

        Assert.Equal(["plumber"],
            (await EntriesAsync(host, token)).Select(entry => entry.GetProperty("queryText").GetString()));
    }

    [Fact]
    public async Task A_search_with_a_logged_out_access_token_is_answered_but_not_kept()
    {
        // ID-05.1: the token outlives its session by up to 15 minutes. Search answers guests too, so it checks the
        // session itself before keeping anything, over the write's own connection (DEC-025 item 2).
        await using var host = Host();
        var phone = AuthTestHost.NewPhone();
        var token = AuthTestHost.AccessTokenOf(await host.SignInWithConsentsAsync(phone));
        await SearchAsync(host, token, $"/v1/search?q=plumber&{Near}");
        await host.LogoutAsync(token, null);

        await SearchAsync(host, token, $"/v1/search?q=ceiling+fan&{Near}");

        var signedInAgain = AuthTestHost.AccessTokenOf(await host.SignInAsync(phone));
        Assert.Equal(["plumber"],
            (await EntriesAsync(host, signedInAgain)).Select(entry => entry.GetProperty("queryText").GetString()));
    }

    [Fact]
    public async Task A_user_removes_one_entry_or_clears_them_all_and_cannot_touch_anyone_elses()
    {
        await using var host = Host();
        var token = await SignedInTokenAsync(host);
        var otherToken = await SignedInTokenAsync(host);
        await SearchAsync(host, token, $"/v1/search?q=fan&{Near}");
        await SearchAsync(host, token, $"/v1/search?q=tap&{Near}");
        var fanId = (await EntriesAsync(host, token))[1].GetProperty("id").GetGuid();

        var byOther = await host.SendSignedInAsync(HttpMethod.Delete, $"{History}/{fanId}", otherToken);
        var removed = await host.SendSignedInAsync(HttpMethod.Delete, $"{History}/{fanId}", token);
        var again = await host.SendSignedInAsync(HttpMethod.Delete, $"{History}/{fanId}", token);
        var afterRemoving = await EntriesAsync(host, token);
        var cleared = await host.SendSignedInAsync(HttpMethod.Delete, History, token);

        Assert.Equal(HttpStatusCode.NotFound, byOther.StatusCode);
        Assert.Equal("not_found", await AuthTestHost.ErrorCodeOf(byOther));
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, again.StatusCode);
        Assert.Equal(["tap"], afterRemoving.Select(entry => entry.GetProperty("queryText").GetString()));
        Assert.Equal(HttpStatusCode.NoContent, cleared.StatusCode);
        Assert.Empty(await EntriesAsync(host, token));
    }

    [Fact]
    public async Task A_user_turns_recording_off_and_on()
    {
        // ENG-02: disable history recording.
        await using var host = Host();
        var token = await SignedInTokenAsync(host);
        var settings = $"{History}/settings";

        var initially = await host.SendSignedInAsync(HttpMethod.Get, settings, token);
        var turnedOff = await host.SendSignedInAsync(HttpMethod.Put, settings, token,
            new { isRecordingEnabled = false });
        await SearchAsync(host, token, $"/v1/search?q=fan&{Near}");
        var whileOff = await EntriesAsync(host, token);
        var missing = await host.SendSignedInAsync(HttpMethod.Put, settings, token, new { });
        var reread = await host.SendSignedInAsync(HttpMethod.Get, settings, token);

        Assert.True((await AuthTestHost.ReadJsonAsync(initially)).GetProperty("isRecordingEnabled").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, turnedOff.StatusCode);
        Assert.False((await AuthTestHost.ReadJsonAsync(turnedOff)).GetProperty("isRecordingEnabled").GetBoolean());
        Assert.Empty(whileOff);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal("validation_failed", await AuthTestHost.ErrorCodeOf(missing));
        Assert.False((await AuthTestHost.ReadJsonAsync(reread)).GetProperty("isRecordingEnabled").GetBoolean());
    }

    [Fact]
    public async Task Guest_suggestions_are_cached_by_text_and_language_and_signed_in_ones_never()
    {
        // 07 §6: suggestions by prefix and lang, 5 min; a signed-in answer has the user's recent searches.
        await using var host = Host();
        var token = await SignedInTokenAsync(host);
        await SearchAsync(host, token, $"/v1/search?q=plumber+in+HSR&{Near}");

        var guest = await host.Client.GetAsync("/v1/search/suggestions?q=plum&lang=en");
        var signedIn = await host.SendSignedInAsync(HttpMethod.Get, "/v1/search/suggestions?q=plum", token);

        Assert.Equal(HttpStatusCode.OK, guest.StatusCode);
        Assert.Equal("public, max-age=300", guest.Headers.CacheControl?.ToString());
        Assert.Equal(["Authorization"], guest.Headers.Vary);
        var guestSuggestions = SuggestionsOf(await AuthTestHost.ReadJsonAsync(guest));
        Assert.Equal(("Plumbing", "CATEGORY", "en"), guestSuggestions[0]);
        Assert.Equal("no-store", signedIn.Headers.CacheControl?.ToString());
        Assert.Equal([("plumber in HSR", "RECENT", "en"), ("Plumbing", "CATEGORY", "en")],
            SuggestionsOf(await AuthTestHost.ReadJsonAsync(signedIn)).Take(2));
    }

    [Fact]
    public async Task Suggestions_refuse_an_overlong_text_and_answer_nothing_for_a_short_one()
    {
        // API-20.1/20.2: q is at most 200 characters; SRCH-01.2: nothing before 2 characters.
        await using var host = Host();

        var overlong = await host.Client.GetAsync($"/v1/search/suggestions?q={new string('a', 201)}");
        var missing = await host.Client.GetAsync("/v1/search/suggestions");
        var misspelt = await host.Client.GetAsync("/v1/search/suggestions?q=koramangla&lang=kn");

        Assert.Equal(HttpStatusCode.BadRequest, overlong.StatusCode);
        Assert.Equal("no-store", overlong.Headers.CacheControl?.ToString());
        Assert.Equal("validation_failed", await AuthTestHost.ErrorCodeOf(overlong));
        var nothing = await AuthTestHost.ReadJsonAsync(missing);
        Assert.Equal(0, nothing.GetProperty("suggestions").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, nothing.GetProperty("didYouMean").ValueKind);
        var didYouMean = (await AuthTestHost.ReadJsonAsync(misspelt)).GetProperty("didYouMean");
        Assert.Equal(("ಕೋರಮಂಗಲ", "LOCALITY", "kn"), SuggestionOf(didYouMean));
    }

    private AuthTestHost Host(params (string Key, string Value)[] settings) =>
        new(database, settings: UnhurriedSearch.Settings(settings));

    private static async Task<string> SignedInTokenAsync(AuthTestHost host) =>
        AuthTestHost.AccessTokenOf(await host.SignInWithConsentsAsync(AuthTestHost.NewPhone()));

    private static async Task DecideAdultConsentAsync(AuthTestHost host, string token, bool isGranted)
    {
        var consents = new[] { new { type = "AGE_18_PLUS", granted = isGranted, policyVersion = "draft-2026-11" } };
        var response = await host.SendSignedInAsync(HttpMethod.Put, "/v1/me/consents", token, new { consents });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task SearchAsync(AuthTestHost host, string? token, string url)
    {
        var response = await host.SendSignedInAsync(HttpMethod.Get, url, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<List<JsonElement>> EntriesAsync(AuthTestHost host, string token) =>
        (await AuthTestHost.ReadJsonAsync(await host.SendSignedInAsync(HttpMethod.Get, History, token)))
        .GetProperty("items").EnumerateArray().ToList();

    private static List<(string?, string?, string?)> SuggestionsOf(JsonElement response) =>
        response.GetProperty("suggestions").EnumerateArray().Select(SuggestionOf).ToList();

    private static (string?, string?, string?) SuggestionOf(JsonElement suggestion) =>
        (suggestion.GetProperty("text").GetString(), suggestion.GetProperty("kind").GetString(),
            suggestion.GetProperty("locale").GetString());
}
