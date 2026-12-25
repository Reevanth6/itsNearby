using System.Net;
using Dapper;
using ItsNearby.Modules.Identity;
using ItsNearby.Modules.Identity.Contracts;
using Microsoft.Extensions.DependencyInjection;
using static ItsNearby.IntegrationTests.StaffFactorSteps;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-081 slice 2 (design §2, DEC-076): an admin's authenticator code buys one grant for one suspension or lock, with
/// no message sent.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class StaffFactorStepUpTests(PostgresFixture database)
{
    private const string StepUp = "/v1/admin/auth/totp/step-up";

    [Fact]
    public async Task A_new_code_buys_one_grant_for_enforcement_alone()
    {
        await using var host = Host();
        var admin = await StaffAsync(host, "PLATFORM_ADMIN");
        var verifiedAt = await VerifiedAtAsync(admin.UserId);
        host.Clock.Advance(TimeSpan.FromSeconds(30));

        var response = await StepUpAsync(host, admin, CodeNow(host, admin.Secret));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var granted = await AuthTestHost.ReadJsonAsync(response);
        var token = granted.GetProperty("stepUpToken").GetString()!;
        Assert.Equal(host.Clock.UtcNow.AddMinutes(5), granted.GetProperty("expiresAt").GetDateTimeOffset());
        var sessionId = await SessionIdAsync(admin.UserId);
        Assert.False(await SpendAsync(host, sessionId, StepUpPurposes.AdminAction, token));
        Assert.True(await SpendAsync(host, sessionId, StepUpPurposes.StaffEnforcement, token));
        Assert.False(await SpendAsync(host, sessionId, StepUpPurposes.StaffEnforcement, token));
        // DEC-040: only signing in extends the 12 hours.
        Assert.Equal(verifiedAt, await VerifiedAtAsync(admin.UserId));
        Assert.Contains("AUTH_STEPUP SECURITY USER",
            await TestAudit.RowsAboutAsync(database.DataSource, sessionId.ToString()));
    }

    [Fact]
    public async Task A_code_used_to_sign_in_or_to_step_up_is_not_taken_again()
    {
        await using var host = Host();
        var admin = await StaffAsync(host, "PLATFORM_ADMIN");

        var afterSignIn = await StepUpAsync(host, admin, CodeNow(host, admin.Secret));
        host.Clock.Advance(TimeSpan.FromSeconds(30));
        var first = await StepUpAsync(host, admin, CodeNow(host, admin.Secret));
        var second = await StepUpAsync(host, admin, CodeNow(host, admin.Secret));

        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.OK, HttpStatusCode.Unauthorized),
            (afterSignIn.StatusCode, first.StatusCode, second.StatusCode));
        Assert.Equal("totp_invalid", await AuthTestHost.ErrorCodeOf(second));
    }

    [Fact]
    public async Task Wrong_codes_count_with_the_sign_ins_and_lock_the_factor()
    {
        await using var host = Host();
        var admin = await StaffAsync(host, "PLATFORM_ADMIN");
        var wrong = CodeNow(host, admin.Secret) == "000000" ? "111111" : "000000";

        for (var attempt = 0; attempt < 2; attempt++) await VerifyAsync(host, admin.Token, wrong);
        for (var attempt = 0; attempt < 2; attempt++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await StepUpAsync(host, admin, wrong)).StatusCode);
        var locking = await StepUpAsync(host, admin, wrong);
        host.Clock.Advance(TimeSpan.FromSeconds(30));
        var rightButLocked = await StepUpAsync(host, admin, CodeNow(host, admin.Secret));

        Assert.Equal((HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests),
            (locking.StatusCode, rightButLocked.StatusCode));
        Assert.Equal(0, await GrantCountAsync(admin.UserId));
    }

    [Fact]
    public async Task A_moderator_and_an_unverified_admin_are_refused()
    {
        await using var host = Host();
        var moderator = await StaffAsync(host, "MODERATOR");
        var admin = await StaffAsync(host, "PLATFORM_ADMIN");
        var newSession = AuthTestHost.AccessTokenOf(await host.SignInWithConsentsAsync(admin.Phone));
        host.Clock.Advance(TimeSpan.FromSeconds(30));

        var asModerator = await StepUpAsync(host, moderator, CodeNow(host, moderator.Secret));
        var unverified = await StepUpAsync(host, admin with { Token = newSession }, CodeNow(host, admin.Secret));

        Assert.Equal((HttpStatusCode.Forbidden, "forbidden"),
            (asModerator.StatusCode, await AuthTestHost.ErrorCodeOf(asModerator)));
        Assert.Equal((HttpStatusCode.Forbidden, "staff_factor_required"),
            (unverified.StatusCode, await AuthTestHost.ErrorCodeOf(unverified)));
    }

    [Fact]
    public async Task Resetting_the_authenticator_ends_what_its_codes_bought()
    {
        // Security review R-5.
        await using var host = Host();
        var admin = await StaffAsync(host, "PLATFORM_ADMIN");
        host.Clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(HttpStatusCode.OK, (await StepUpAsync(host, admin, CodeNow(host, admin.Secret))).StatusCode);
        Assert.Equal(1, await GrantCountAsync(admin.UserId));

        var reset = await RunCommandAsync(host, StaffFactorVerbs.Reset, admin.UserId, isForced: true);

        Assert.True(reset.IsDone, reset.Message);
        Assert.Equal(0, await GrantCountAsync(admin.UserId));
    }

    [Fact]
    public async Task A_code_by_message_never_unlocks_enforcement()
    {
        // The messages can run out or be taken over with a SIM (design §2), so API-10.6 refuses the purpose.
        await using var host = Host();
        var admin = await StaffAsync(host, "PLATFORM_ADMIN");

        var response = await host.SendSignedInAsync(HttpMethod.Post, "/v1/auth/step-up", admin.Token,
            new { challengeId = Guid.NewGuid(), code = "123456", purpose = StepUpPurposes.StaffEnforcement });

        Assert.Equal((HttpStatusCode.BadRequest, "validation_failed"),
            (response.StatusCode, await AuthTestHost.ErrorCodeOf(response)));
    }

    private static Task<HttpResponseMessage> StepUpAsync(AuthTestHost host, Staff staff, string code) =>
        host.SendSignedInAsync(HttpMethod.Post, StepUp, staff.Token, new { code });

    private async Task<bool> SpendAsync(AuthTestHost host, Guid sessionId, string purpose, string token)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var isSpent = await host.Services.GetRequiredService<IStepUpGrants>()
            .TryConsumeAsync(sessionId, purpose, token, transaction, CancellationToken.None);
        await transaction.CommitAsync();
        return isSpent;
    }

    private AuthTestHost Host() => new(database, settings: new Dictionary<string, string?>
    {
        ["RateLimiting:Guest:BurstRequests"] = "500",
        ["RateLimiting:SignedIn:BurstRequests"] = "500", ["Identity:Otp:VerifyRequestsPerIpPerMinute"] = "500"
    });

    /// <summary>A staff member whose authenticator is enrolled for real, which verifies their session.</summary>
    private async Task<Staff> StaffAsync(AuthTestHost host, string role)
    {
        var phone = AuthTestHost.NewPhone();
        var signedIn = await host.SignInWithConsentsAsync(phone);
        var (userId, token) = (UserIdOf(signedIn), AuthTestHost.AccessTokenOf(signedIn));
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(
            "INSERT INTO identity.role_assignments (id, user_id, role) VALUES (@id, @userId, @role)",
            new { id = Guid.CreateVersion7(), userId, role });
        return new Staff(userId, phone, token, await EnrolAsync(host, phone, token, userId));
    }

    private async Task<Guid> SessionIdAsync(Guid userId) =>
        await ScalarAsync<Guid>("SELECT id FROM identity.sessions WHERE user_id = @userId", userId);

    private async Task<DateTime> VerifiedAtAsync(Guid userId) =>
        await ScalarAsync<DateTime>("SELECT staff_verified_at FROM identity.sessions WHERE user_id = @userId", userId);

    private async Task<int> GrantCountAsync(Guid userId) => await ScalarAsync<int>("""
        SELECT count(*)::int FROM identity.step_up_grants grants JOIN identity.sessions session
          ON session.id = grants.session_id
        WHERE session.user_id = @userId AND grants.purpose = 'STAFF_ENFORCEMENT'
        """, userId);

    private async Task<T> ScalarAsync<T>(string sql, Guid userId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return (await connection.ExecuteScalarAsync<T>(sql, new { userId }))!;
    }

    private sealed record Staff(Guid UserId, string Phone, string Token, string Secret);
}
