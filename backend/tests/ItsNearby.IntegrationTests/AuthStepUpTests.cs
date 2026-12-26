using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dapper;
using ItsNearby.Modules.Identity;
using ItsNearby.Modules.Identity.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>ST-012 step-up OTP: API-10.6, 01 §1.3, 03 §4.2 step_up_required, T-02 account takeover.</summary>
[Collection(PostgresCollection.Name)]
public sealed class AuthStepUpTests(PostgresFixture database)
{
    private const string Purpose = StepUpPurposes.AccountDeletion;

    [Fact]
    public async Task A_signed_in_user_confirms_with_a_code_and_gets_a_5_minute_single_use_grant()
    {
        await using var host = new AuthTestHost(database);
        var (phone, signedIn) = await SignInAsync(host);

        var challengeId = await StartStepUpAsync(host, signedIn, phone);
        var response = await StepUpAsync(host, signedIn, challengeId, host.LatestCodeFor(phone), Purpose);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var grant = await AuthTestHost.ReadJsonAsync(response);
        Assert.Equal(host.Clock.UtcNow.AddMinutes(5), grant.GetProperty("expiresAt").GetDateTimeOffset());
        var token = grant.GetProperty("stepUpToken").GetString();
        Assert.True(await ConsumeAsync(host, signedIn, Purpose, token));
        Assert.False(await ConsumeAsync(host, signedIn, Purpose, token));
    }

    [Fact]
    public async Task A_grant_works_only_for_its_purpose_its_session_and_within_5_minutes()
    {
        await using var host = new AuthTestHost(database);
        var (phone, signedIn) = await SignInAsync(host);
        var token = await GrantAsync(host, phone, signedIn);
        var otherSession = (await SignInAsync(host, phone)).SignedIn;

        Assert.False(await ConsumeAsync(host, signedIn, StepUpPurposes.OwnershipTransfer, token));
        Assert.False(await ConsumeAsync(host, otherSession, Purpose, token));
        Assert.False(await ConsumeAsync(host, signedIn, Purpose, null));
        host.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.False(await ConsumeAsync(host, signedIn, Purpose, token));
    }

    [Fact]
    public async Task A_grant_dies_with_its_session()
    {
        // Logout revokes the session; the 15-min JWT must not keep a grant usable (01 §1.3).
        await using var host = new AuthTestHost(database);
        var (phone, signedIn) = await SignInAsync(host);
        var token = await GrantAsync(host, phone, signedIn);
        Assert.Equal(HttpStatusCode.NoContent,
            (await host.LogoutAsync(AuthTestHost.AccessTokenOf(signedIn), null)).StatusCode);

        Assert.False(await ConsumeAsync(host, signedIn, Purpose, token));
    }

    [Fact]
    public async Task A_grant_cannot_be_spent_once_its_user_is_no_longer_active()
    {
        // A user locked or suspended after getting a grant must not finish the sensitive action (T-02).
        await using var host = new AuthTestHost(database);
        var (phone, signedIn) = await SignInAsync(host);
        var token = await GrantAsync(host, phone, signedIn);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("UPDATE identity.users SET status = 'LOCKED' WHERE phone_e164 = @phone",
            new { phone });

        Assert.False(await ConsumeAsync(host, signedIn, Purpose, token));
    }

    [Fact]
    public async Task A_grant_cannot_be_spent_in_a_finished_transaction()
    {
        // A consumer bug must never silently spend (or lose) a grant.
        await using var host = new AuthTestHost(database);
        var (phone, signedIn) = await SignInAsync(host);
        var token = await GrantAsync(host, phone, signedIn);
        var grants = host.Services.GetRequiredService<IStepUpGrants>();
        var sessionId = SessionOf(signedIn).SessionId;
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var committed = await connection.BeginTransactionAsync();
        await committed.CommitAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            grants.TryConsumeAsync(sessionId, Purpose, token, committed, CancellationToken.None));
        Assert.True(await ConsumeAsync(host, signedIn, Purpose, token)); // still unspent
    }

    [Fact]
    public async Task A_guest_cannot_request_a_step_up_code()
    {
        await using var host = new AuthTestHost(database);

        var response = await host.Client.PostAsync("/v1/auth/otp/challenges",
            JsonContent.Create(new { phone = AuthTestHost.NewPhone(), purpose = "STEP_UP", stepUpPurpose = Purpose }));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Step_up_codes_go_only_to_the_account_phone()
    {
        // An attacker holding a session can't route the confirmation code to a number they control (T-02).
        await using var host = new AuthTestHost(database);
        var (_, signedIn) = await SignInAsync(host);

        var response = await RequestStepUpChallengeAsync(host, signedIn, AuthTestHost.NewPhone());

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("forbidden", await AuthTestHost.ErrorCodeOf(response));
    }

    [Fact]
    public async Task A_logged_out_session_can_neither_request_nor_use_a_step_up_code()
    {
        // The JWT outlives logout by up to 15 min; step-up re-checks that the session is still live.
        await using var host = new AuthTestHost(database);
        var (phone, signedIn) = await SignInAsync(host);
        var challengeId = await StartStepUpAsync(host, signedIn, phone);
        Assert.Equal(HttpStatusCode.NoContent,
            (await host.LogoutAsync(AuthTestHost.AccessTokenOf(signedIn), null)).StatusCode);

        var newChallenge = await RequestStepUpChallengeAsync(host, signedIn, phone);
        var grant = await StepUpAsync(host, signedIn, challengeId, host.LatestCodeFor(phone), Purpose);

        Assert.Equal(HttpStatusCode.Unauthorized, newChallenge.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, grant.StatusCode);
    }

    [Fact]
    public async Task A_sign_in_code_cannot_be_used_for_step_up_and_a_step_up_code_cannot_sign_in()
    {
        await using var host = new AuthTestHost(database);
        var (phone, signedIn) = await SignInAsync(host);
        var loginChallengeId = await host.StartChallengeAsync(phone);
        var stepUpChallengeId = await StartStepUpAsync(host, signedIn, phone);
        var stepUpCode = host.LatestCodeFor(phone);

        var signInWithStepUpCode = await host.VerifyAsync(stepUpChallengeId, stepUpCode);
        var stepUpWithLoginChallenge = await StepUpAsync(host, signedIn, loginChallengeId, "123456", Purpose);

        Assert.Equal("otp_invalid", await AuthTestHost.ErrorCodeOf(signInWithStepUpCode));
        Assert.Equal("otp_invalid", await AuthTestHost.ErrorCodeOf(stepUpWithLoginChallenge));
        Assert.Equal(HttpStatusCode.OK, (await StepUpAsync(host, signedIn, stepUpChallengeId, stepUpCode, Purpose))
            .StatusCode);
    }

    [Fact]
    public async Task Another_users_step_up_challenge_fails_like_a_wrong_code_and_costs_its_owner_nothing()
    {
        await using var host = new AuthTestHost(database);
        var (victimPhone, victim) = await SignInAsync(host);
        var (_, attacker) = await SignInAsync(host);
        var victimChallengeId = await StartStepUpAsync(host, victim, victimPhone);

        var response = await StepUpAsync(host, attacker, victimChallengeId, "000000", Purpose);

        Assert.Equal("otp_invalid", await AuthTestHost.ErrorCodeOf(response));
        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>(
            "SELECT attempts FROM identity.otp_challenges WHERE id = @victimChallengeId", new { victimChallengeId }));
    }

    [Fact]
    public async Task Five_wrong_step_up_codes_lock_the_challenge()
    {
        await using var host = new AuthTestHost(database);
        var (phone, signedIn) = await SignInAsync(host);
        var challengeId = await StartStepUpAsync(host, signedIn, phone);
        var rightCode = host.LatestCodeFor(phone);
        var wrongCode = rightCode == "000000" ? "111111" : "000000";
        for (var attempt = 0; attempt < 5; attempt++)
            await StepUpAsync(host, signedIn, challengeId, wrongCode, Purpose);

        var locked = await StepUpAsync(host, signedIn, challengeId, rightCode, Purpose);

        Assert.Equal(HttpStatusCode.TooManyRequests, locked.StatusCode);
    }

    [Theory]
    [InlineData(true, "123456", Purpose)]
    [InlineData(false, "12345", Purpose)]
    [InlineData(false, null, Purpose)]
    [InlineData(false, "123456", "DELETE_EVERYTHING")]
    [InlineData(false, "123456", null)]
    public async Task Invalid_step_up_requests_are_rejected(bool isChallengeIdMissing, string? code, string? purpose)
    {
        await using var host = new AuthTestHost(database);
        var (_, signedIn) = await SignInAsync(host);
        Guid? challengeId = isChallengeIdMissing ? null : Guid.CreateVersion7();

        var response = await PostAsSignedIn(host, signedIn, "/v1/auth/step-up", new { challengeId, code, purpose });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Step_up_needs_a_signed_in_caller()
    {
        await using var host = new AuthTestHost(database);

        var response = await host.Client.PostAsync("/v1/auth/step-up",
            JsonContent.Create(new { challengeId = Guid.CreateVersion7(), code = "123456", purpose = Purpose }));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_grant_is_never_spent_through_a_transaction_without_a_connection()
    {
        // IStepUpGrants: a caller bug (no open transaction) fails loudly instead of skipping the check.
        // Kept in this suite with the normal path, so branch coverage of the check is measured in one run.
        await using var host = new AuthTestHost(database);
        var grants = host.Services.GetRequiredService<IStepUpGrants>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => grants.TryConsumeAsync(Guid.CreateVersion7(),
            Purpose, "token", new ConnectionlessTransaction(), CancellationToken.None));
    }

    private sealed class ConnectionlessTransaction : System.Data.Common.DbTransaction
    {
        public override System.Data.IsolationLevel IsolationLevel => System.Data.IsolationLevel.ReadCommitted;
        protected override System.Data.Common.DbConnection? DbConnection => null;
        public override void Commit() { }
        public override void Rollback() { }
    }

    /// <summary>Spends a grant the way a consuming module does: through the contract, in its own transaction.</summary>
    private async Task<bool> ConsumeAsync(AuthTestHost host, JsonElement signedIn, string purpose, string? token)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var isConsumed = await host.Services.GetRequiredService<IStepUpGrants>().TryConsumeAsync(
            SessionOf(signedIn).SessionId, purpose, token, transaction, CancellationToken.None);
        await transaction.CommitAsync();
        return isConsumed;
    }

    private static async Task<(string Phone, JsonElement SignedIn)> SignInAsync(AuthTestHost host, string? phone = null)
    {
        phone ??= AuthTestHost.NewPhone();
        return (phone, await host.SignInAsync(phone));
    }

    private static async Task<string> GrantAsync(AuthTestHost host, string phone, JsonElement signedIn)
    {
        var challengeId = await StartStepUpAsync(host, signedIn, phone);
        var response = await StepUpAsync(host, signedIn, challengeId, host.LatestCodeFor(phone), Purpose);
        return (await AuthTestHost.ReadJsonAsync(response)).GetProperty("stepUpToken").GetString()!;
    }

    private static async Task<Guid> StartStepUpAsync(AuthTestHost host, JsonElement signedIn, string phone)
    {
        var response = await RequestStepUpChallengeAsync(host, signedIn, phone);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await AuthTestHost.ReadJsonAsync(response)).GetProperty("challengeId").GetGuid();
    }

    private static Task<HttpResponseMessage> RequestStepUpChallengeAsync(AuthTestHost host, JsonElement signedIn,
        string phone) =>
        PostAsSignedIn(host, signedIn, "/v1/auth/otp/challenges",
            new { phone, purpose = "STEP_UP", stepUpPurpose = Purpose });

    private static Task<HttpResponseMessage> StepUpAsync(AuthTestHost host, JsonElement signedIn, Guid challengeId,
        string code, string purpose) =>
        PostAsSignedIn(host, signedIn, "/v1/auth/step-up", new { challengeId, code, purpose });

    private static Task<HttpResponseMessage> PostAsSignedIn(AuthTestHost host, JsonElement signedIn, string path,
        object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", AuthTestHost.AccessTokenOf(signedIn));
        return host.Client.SendAsync(request);
    }

    /// <summary>The caller as the API sees it, read from the access token's claims.</summary>
    private static SignedInSession SessionOf(JsonElement signedIn)
    {
        var token = new Microsoft.IdentityModel.JsonWebTokens.JsonWebToken(AuthTestHost.AccessTokenOf(signedIn));
        var sessionId = token.GetClaim(IdentityClaims.SessionId).Value;
        return new SignedInSession(Guid.Parse(token.Subject), Guid.Parse(sessionId));
    }
}
