using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-011 profile: API-10.7 GET /v1/me, API-10.8 PATCH /v1/me (ID-05: display name, preferred language).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AccountMeTests(PostgresFixture database)
{
    [Fact]
    public async Task A_new_user_sees_their_masked_phone_and_default_profile()
    {
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var signedIn = await host.SignInAsync(phone);

        var response = await GetMeAsync(host, signedIn);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await AuthTestHost.ReadJsonAsync(response);
        Assert.Equal(signedIn.GetProperty("user").GetProperty("id").GetGuid(), me.GetProperty("id").GetGuid());
        Assert.DoesNotContain(phone[3..], me.GetProperty("phoneMasked").GetString());
        Assert.Equal(phone[^4..], me.GetProperty("phoneMasked").GetString()![^4..]);
        Assert.Equal(JsonValueKind.Null, me.GetProperty("displayName").ValueKind);
        Assert.Equal("en", me.GetProperty("preferredLocale").GetString());
        Assert.Equal(0, me.GetProperty("roles").GetArrayLength());
        Assert.False(me.GetProperty("hasProviderAccess").GetBoolean());
    }

    [Fact]
    public async Task Patch_changes_only_the_fields_sent()
    {
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());

        var named = await PatchMeAsync(host, signedIn, new { displayName = "  Asha K  " });
        var relocalised = await PatchMeAsync(host, signedIn, new { preferredLocale = "kn" });

        Assert.Equal("Asha K", (await AuthTestHost.ReadJsonAsync(named)).GetProperty("displayName").GetString());
        var me = await AuthTestHost.ReadJsonAsync(relocalised);
        Assert.Equal("Asha K", me.GetProperty("displayName").GetString());
        Assert.Equal("kn", me.GetProperty("preferredLocale").GetString());
        var reread = await AuthTestHost.ReadJsonAsync(await GetMeAsync(host, signedIn));
        Assert.Equal("kn", reread.GetProperty("preferredLocale").GetString());
    }

    [Theory]
    [InlineData("ಆಶಾ")]
    [InlineData("ಕನ್\u200Cನಡ")] // zero-width non-joiner
    [InlineData("ಕನ್\u200Dನಡ")] // zero-width joiner
    public async Task A_kannada_display_name_is_kept_as_typed(string displayName)
    {
        // D013 bilingual: Kannada script, including the joiners its spelling needs, is ordinary text.
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());

        var response = await PatchMeAsync(host, signedIn, new { displayName });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(displayName,
            (await AuthTestHost.ReadJsonAsync(response)).GetProperty("displayName").GetString());
    }

    [Theory]
    [InlineData("   ", null)]
    [InlineData("a-name-that-is-far-too-long-for-a-display-name-on-itsnearby-x", null)]
    [InlineData("Asha\u0007", null)]
    [InlineData("Asha\u202Eahsa", null)] // right-to-left override: reads differently from what it is
    [InlineData("Asha\u200B", null)] // zero-width space
    [InlineData("Asha\U000E0041", null)] // tag character above U+FFFF, sent as a surrogate pair
    [InlineData("\u3164", null)] // a Hangul filler alone: a name that looks empty
    [InlineData(null, "fr")]
    public async Task Invalid_profile_changes_are_400(string? displayName, string? preferredLocale)
    {
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());

        var response = await PatchMeAsync(host, signedIn, new { displayName, preferredLocale });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await AuthTestHost.ErrorCodeOf(response));
    }

    [Fact]
    public async Task Display_name_length_counts_characters_not_utf16_units()
    {
        // 03 §3.1 identity.users CHECK uses char_length (code points); an emoji is 2 UTF-16 units.
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        var sixtyEmoji = string.Concat(Enumerable.Repeat("\U0001F600", 60));

        var accepted = await PatchMeAsync(host, signedIn, new { displayName = sixtyEmoji });
        var refused = await PatchMeAsync(host, signedIn, new { displayName = sixtyEmoji + "\U0001F600" });

        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal(sixtyEmoji, (await AuthTestHost.ReadJsonAsync(accepted)).GetProperty("displayName").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("validation_failed", await AuthTestHost.ErrorCodeOf(refused));
    }

    [Fact]
    public async Task A_logged_out_access_token_can_neither_read_nor_change_the_profile()
    {
        // The JWT outlives logout by up to 15 min; account endpoints re-check the session.
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        await host.LogoutAsync(AuthTestHost.AccessTokenOf(signedIn), null);

        Assert.Equal(HttpStatusCode.Unauthorized, (await GetMeAsync(host, signedIn)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await PatchMeAsync(host, signedIn, new { displayName = "Asha" })).StatusCode);
    }

    [Fact]
    public async Task A_guest_has_no_profile()
    {
        await using var host = new AuthTestHost(database);

        var response = await host.Client.GetAsync("/v1/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static Task<HttpResponseMessage> GetMeAsync(AuthTestHost host, JsonElement signedIn) =>
        host.SendSignedInAsync(HttpMethod.Get, "/v1/me", AuthTestHost.AccessTokenOf(signedIn));

    private static Task<HttpResponseMessage> PatchMeAsync(AuthTestHost host, JsonElement signedIn, object body) =>
        host.SendSignedInAsync(HttpMethod.Patch, "/v1/me", AuthTestHost.AccessTokenOf(signedIn), body);
}
