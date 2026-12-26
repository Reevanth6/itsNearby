using System.Net;
using System.Text.Json;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-115 (design §3.3; security review S-7, A-9): a step-up code is sent for one action and unlocks no other, and goes
/// to the account's own phone when the page, which knows that phone masked only, gives none.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class StepUpActionTests(PostgresFixture database)
{
    private const string Challenges = "/v1/auth/otp/challenges";

    [Fact]
    public async Task A_code_sent_for_the_file_cant_delete_the_account_and_still_gives_the_file()
    {
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var token = AuthTestHost.AccessTokenOf(await host.SignInAsync(phone));
        var challengeId = await StartedAsync(host, token, new { purpose = "STEP_UP", stepUpPurpose = "DATA_EXPORT" });
        var code = host.LatestCodeFor(phone);

        var deletion = await StepUpAsync(host, token, challengeId, code, "ACCOUNT_DELETION");
        var export = await StepUpAsync(host, token, challengeId, code, "DATA_EXPORT");

        // Like a wrong code, so nothing is learnt, and no attempt is spent.
        Assert.Equal((HttpStatusCode.Unauthorized, "otp_invalid"),
            (deletion.StatusCode, await AuthTestHost.ErrorCodeOf(deletion)));
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
    }

    [Fact]
    public async Task Without_a_phone_the_code_goes_to_the_accounts_own()
    {
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var token = AuthTestHost.AccessTokenOf(await host.SignInAsync(phone));

        var response = await host.SendSignedInAsync(HttpMethod.Post, Challenges, token,
            new { purpose = "STEP_UP", stepUpPurpose = "DATA_EXPORT" });

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var challenge = await AuthTestHost.ReadJsonAsync(response);
        Assert.EndsWith(phone[^4..], challenge.GetProperty("maskedPhone").GetString());
    }

    [Theory]
    [InlineData("""{"purpose":"STEP_UP"}""", "stepUpPurpose")]
    [InlineData("""{"purpose":"STEP_UP","stepUpPurpose":"STAFF_ENFORCEMENT"}""", "stepUpPurpose")]
    [InlineData("""{"purpose":"STEP_UP","stepUpPurpose":"DATA_EXPORT","phone":"98765"}""", "phone")]
    [InlineData("""{"purpose":"LOGIN","stepUpPurpose":"DATA_EXPORT"}""", "phone")]
    public async Task A_code_for_no_known_action_or_a_sign_in_without_a_phone_is_refused(string body, string field)
    {
        // STAFF_ENFORCEMENT needs the authenticator app alone (DEC-076).
        await using var host = new AuthTestHost(database);
        var token = AuthTestHost.AccessTokenOf(await host.SignInAsync(AuthTestHost.NewPhone()));

        var response = await host.SendSignedInAsync(HttpMethod.Post, Challenges, token,
            JsonDocument.Parse(body).RootElement);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.StartsWith(field, (await AuthTestHost.ReadJsonAsync(response)).GetProperty("detail").GetString());
    }

    private static async Task<Guid> StartedAsync(AuthTestHost host, string token, object body)
    {
        var response = await host.SendSignedInAsync(HttpMethod.Post, Challenges, token, body);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await AuthTestHost.ReadJsonAsync(response)).GetProperty("challengeId").GetGuid();
    }

    private static Task<HttpResponseMessage> StepUpAsync(AuthTestHost host, string token, Guid challengeId, string code,
        string purpose) =>
        host.SendSignedInAsync(HttpMethod.Post, "/v1/auth/step-up", token, new { challengeId, code, purpose });
}
