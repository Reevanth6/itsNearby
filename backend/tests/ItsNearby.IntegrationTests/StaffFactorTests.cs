using System.Net;
using Dapper;
using ItsNearby.Modules.Identity;
using static ItsNearby.IntegrationTests.StaffFactorSteps;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-091 (01 §1.3–1.4, UX-AD-01, DEC-040): staff enrol an authenticator with a one-time code from an admin and a
/// step-up, then type a code on each session. Staff endpoints answer only a session verified in the last 12 hours
/// and used in the last 30 minutes, while the factor is ACTIVE.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class StaffFactorTests(PostgresFixture database)
{
    private const string AdminReport = "/v1/admin/search/zero-results";

    [Fact]
    public async Task A_moderator_enrols_with_a_code_and_a_step_up_and_then_reaches_staff_endpoints()
    {
        await using var host = Host();
        var staff = await StaffAsync(host);
        var before = await ReportAsync(host, staff.Token);
        var issued = await RunCommandAsync(host, StaffFactorVerbs.Issue, staff.UserId);

        var withoutStepUp = await host.SendSignedInAsync(HttpMethod.Post, Enrol, staff.Token,
            new { enrolmentCode = issued.EnrolmentCode });
        var secret = await StartEnrolmentAsync(host, staff.Phone, staff.Token, issued.EnrolmentCode!);
        var beforeConfirm = await ReportAsync(host, staff.Token);
        var confirmed = await host.SendSignedInAsync(HttpMethod.Post, Confirm, staff.Token,
            new { code = CodeNow(host, secret) });

        Assert.Equal(HttpStatusCode.Forbidden, before.StatusCode);
        Assert.Equal("staff_factor_required", await AuthTestHost.ErrorCodeOf(before));
        Assert.Equal("step_up_required", await AuthTestHost.ErrorCodeOf(withoutStepUp));
        Assert.Equal(HttpStatusCode.Forbidden, beforeConfirm.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        Assert.Equal("no-store", confirmed.Headers.CacheControl?.ToString());
        Assert.Equal(HttpStatusCode.OK, (await ReportAsync(host, staff.Token)).StatusCode);
        var factorId = await FactorIdAsync(staff.UserId);
        Assert.Equal(["STAFF_FACTOR_ENROLLED SECURITY USER"],
            await TestAudit.RowsAboutAsync(database.DataSource, factorId.ToString()));
        Assert.Equal(["STAFF_ENROLMENT_CODE_ISSUED SECURITY SYSTEM"],
            await TestAudit.RowsAboutAsync(database.DataSource, staff.UserId.ToString()));
    }

    [Fact]
    public async Task An_enrolment_code_works_once_for_its_own_staff_member_and_only_while_valid()
    {
        await using var host = Host();
        var staff = await StaffAsync(host);
        var other = await StaffAsync(host);
        var othersCode = (await RunCommandAsync(host, StaffFactorVerbs.Issue, other.UserId)).EnrolmentCode!;
        var ownCode = (await RunCommandAsync(host, StaffFactorVerbs.Issue, staff.UserId)).EnrolmentCode!;

        var withOthers = await StartEnrolmentResponseAsync(host, staff.Phone, staff.Token, othersCode);
        var malformed = await StartEnrolmentResponseAsync(host, staff.Phone, staff.Token, "not-a-code");
        host.Clock.Advance(TimeSpan.FromHours(25));
        var expired = await StartEnrolmentResponseAsync(host, staff.Phone, staff.Token, ownCode);

        foreach (var refused in new[] { withOthers, malformed, expired })
        {
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            Assert.Equal("enrolment_code_invalid", await AuthTestHost.ErrorCodeOf(refused));
        }
        var fresh = (await RunCommandAsync(host, StaffFactorVerbs.Issue, staff.UserId)).EnrolmentCode!;
        // Typed as people do: lower case, in groups.
        var typed = string.Join(' ', fresh.ToLowerInvariant().Chunk(4).Select(group => new string(group)));
        await StartEnrolmentAsync(host, staff.Phone, staff.Token, typed);
        var reused = await StartEnrolmentResponseAsync(host, staff.Phone, staff.Token, fresh);
        Assert.Equal("enrolment_code_invalid", await AuthTestHost.ErrorCodeOf(reused));
    }

    [Fact]
    public async Task An_active_factor_is_not_replaced_and_an_unconfirmed_set_up_dies_after_15_minutes()
    {
        await using var host = Host();
        var staff = await StaffAsync(host);
        await EnrolAsync(host, staff.Phone, staff.Token, staff.UserId);
        var lateStaff = await StaffAsync(host);
        var code = (await RunCommandAsync(host, StaffFactorVerbs.Issue, lateStaff.UserId)).EnrolmentCode!;
        var lateSecret = await StartEnrolmentAsync(host, lateStaff.Phone, lateStaff.Token, code);

        var again = await StartEnrolmentResponseAsync(host, staff.Phone, staff.Token,
            (await RunCommandAsync(host, StaffFactorVerbs.Issue, staff.UserId)).EnrolmentCode!);
        host.Clock.Advance(TimeSpan.FromMinutes(16));
        var late = await host.SendSignedInAsync(HttpMethod.Post, Confirm, lateStaff.Token,
            new { code = CodeNow(host, lateSecret) });
        var verifyWithoutFactor = await VerifyAsync(host, lateStaff.Token, CodeNow(host, lateSecret));

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("staff_factor_active", await AuthTestHost.ErrorCodeOf(again));
        Assert.Equal(HttpStatusCode.NotFound, late.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, verifyWithoutFactor.StatusCode);
        Assert.Equal("staff_factor_not_enrolled", await AuthTestHost.ErrorCodeOf(verifyWithoutFactor));
    }

    [Fact]
    public async Task A_new_set_up_replaces_one_still_waiting_and_a_missing_code_counts_as_wrong()
    {
        await using var host = Host();
        var staff = await StaffAsync(host);
        var first = (await RunCommandAsync(host, StaffFactorVerbs.Issue, staff.UserId)).EnrolmentCode!;
        var firstSecret = await StartEnrolmentAsync(host, staff.Phone, staff.Token, first);
        var firstFactor = await FactorIdAsync(staff.UserId);

        var second = (await RunCommandAsync(host, StaffFactorVerbs.Issue, staff.UserId)).EnrolmentCode!;
        var secondSecret = await StartEnrolmentAsync(host, staff.Phone, staff.Token, second);
        var withoutCode = await host.SendSignedInAsync(HttpMethod.Post, Confirm, staff.Token, new { });
        var withFirst = await host.SendSignedInAsync(HttpMethod.Post, Confirm, staff.Token,
            new { code = CodeNow(host, firstSecret) });
        var withSecond = await host.SendSignedInAsync(HttpMethod.Post, Confirm, staff.Token,
            new { code = CodeNow(host, secondSecret) });

        Assert.NotEqual(firstSecret, secondSecret);
        Assert.Equal("totp_invalid", await AuthTestHost.ErrorCodeOf(withoutCode));
        Assert.Equal(HttpStatusCode.Unauthorized, withFirst.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, withSecond.StatusCode);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Equal("REVOKED", await connection.ExecuteScalarAsync<string>(
            "SELECT status FROM identity.staff_factors WHERE id = @firstFactor", new { firstFactor }));
        Assert.Equal(["STAFF_FACTOR_REVOKED SECURITY USER"],
            await TestAudit.RowsAboutAsync(database.DataSource, firstFactor.ToString()));
    }

    [Fact]
    public async Task Each_new_sign_in_needs_a_code_and_a_used_code_is_not_taken_again()
    {
        await using var host = Host();
        var staff = await StaffAsync(host);
        var secret = await EnrolAsync(host, staff.Phone, staff.Token, staff.UserId);
        var usedCode = CodeNow(host, secret);
        var second = AuthTestHost.AccessTokenOf(await host.SignInWithConsentsAsync(staff.Phone));

        var beforeVerify = await ReportAsync(host, second);
        var replayed = await VerifyAsync(host, second, usedCode);
        host.Clock.Advance(TimeSpan.FromSeconds(30));
        var verified = await VerifyAsync(host, second, CodeNow(host, secret));

        Assert.Equal("staff_factor_required", await AuthTestHost.ErrorCodeOf(beforeVerify));
        Assert.Equal(HttpStatusCode.Unauthorized, replayed.StatusCode);
        Assert.Equal("totp_invalid", await AuthTestHost.ErrorCodeOf(replayed));
        Assert.Equal(HttpStatusCode.NoContent, verified.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ReportAsync(host, second)).StatusCode);
    }

    [Fact]
    public async Task Verification_ends_after_30_idle_minutes_and_after_12_hours()
    {
        await using var host = Host();
        var staff = await StaffAsync(host);
        var secret = await EnrolAsync(host, staff.Phone, staff.Token, staff.UserId);

        host.Clock.Advance(TimeSpan.FromMinutes(29));
        var stillActive = await ReportAsync(host, staff.Token);
        host.Clock.Advance(TimeSpan.FromMinutes(29));
        var withinIdle = await ReportAsync(host, staff.Token);
        host.Clock.Advance(TimeSpan.FromMinutes(31));
        var idle = await ReportAsync(host, staff.Token);
        var verifiedAgain = await VerifyAsync(host, staff.Token, CodeNow(host, secret));
        Assert.Equal(HttpStatusCode.NoContent, verifiedAgain.StatusCode);
        await using (var connection = await database.DataSource.OpenConnectionAsync())
            await connection.ExecuteAsync(
                "UPDATE identity.sessions SET staff_verified_at = staff_verified_at - interval '12 hours' " +
                "WHERE user_id = @UserId", new { staff.UserId });
        var tooOld = await ReportAsync(host, staff.Token);

        Assert.Equal(HttpStatusCode.OK, stillActive.StatusCode);
        Assert.Equal(HttpStatusCode.OK, withinIdle.StatusCode);
        Assert.Equal("staff_factor_required", await AuthTestHost.ErrorCodeOf(idle));
        Assert.Equal("staff_factor_required", await AuthTestHost.ErrorCodeOf(tooOld));
    }

    [Fact]
    public async Task A_refresh_keeps_the_sessions_verification()
    {
        await using var host = Host();
        var staff = await StaffAsync(host);
        await EnrolAsync(host, staff.Phone, staff.Token, staff.UserId);

        var refreshed = await host.RefreshAsync(staff.RefreshToken);
        var token = (await AuthTestHost.ReadJsonAsync(refreshed)).GetProperty("accessToken").GetString();

        Assert.Equal(HttpStatusCode.OK, (await ReportAsync(host, token!)).StatusCode);
    }

    [Fact]
    public async Task Revoking_a_factor_ends_staff_access_at_once()
    {
        await using var host = Host();
        var staff = await StaffAsync(host);
        await EnrolAsync(host, staff.Phone, staff.Token, staff.UserId);
        var factorId = await FactorIdAsync(staff.UserId);

        var revoked = await RunCommandAsync(host, StaffFactorVerbs.Revoke, staff.UserId);

        Assert.True(revoked.IsDone);
        Assert.Null(revoked.EnrolmentCode);
        Assert.Equal("staff_factor_required", await AuthTestHost.ErrorCodeOf(await ReportAsync(host, staff.Token)));
        Assert.Equal(["STAFF_FACTOR_ENROLLED SECURITY USER", "STAFF_FACTOR_REVOKED SECURITY SYSTEM"],
            await TestAudit.RowsAboutAsync(database.DataSource, factorId.ToString()));
    }

    [Fact]
    public async Task A_session_verified_with_a_revoked_factor_stays_out_after_a_new_one_is_enrolled()
    {
        // Architect review: a reset for a stolen device must not hand staff access back to the thief's session.
        await using var host = Host();
        var staff = await StaffAsync(host);
        var oldSecret = await EnrolAsync(host, staff.Phone, staff.Token, staff.UserId);
        var thief = AuthTestHost.AccessTokenOf(await host.SignInWithConsentsAsync(staff.Phone));
        host.Clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(HttpStatusCode.NoContent, (await VerifyAsync(host, thief, CodeNow(host, oldSecret))).StatusCode);

        var reset = await RunCommandAsync(host, StaffFactorVerbs.Reset, staff.UserId);
        var afterReset = await ReportAsync(host, thief);
        var newSecret = await StartEnrolmentAsync(host, staff.Phone, staff.Token, reset.EnrolmentCode!);
        var confirmed = await host.SendSignedInAsync(HttpMethod.Post, Confirm, staff.Token,
            new { code = CodeNow(host, newSecret) });
        var afterNewFactor = await ReportAsync(host, thief);

        Assert.Equal("staff_factor_required", await AuthTestHost.ErrorCodeOf(afterReset));
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
        Assert.Equal("staff_factor_required", await AuthTestHost.ErrorCodeOf(afterNewFactor));
        Assert.Equal(HttpStatusCode.OK, (await ReportAsync(host, staff.Token)).StatusCode);
    }

    private AuthTestHost Host() => new(database, settings: new Dictionary<string, string?>
    {
        ["RateLimiting:Guest:BurstRequests"] = "500",
        ["RateLimiting:SignedIn:BurstRequests"] = "500", ["Identity:Otp:VerifyRequestsPerIpPerMinute"] = "500"
    });

    private Task<HttpResponseMessage> ReportAsync(AuthTestHost host, string token) =>
        host.SendSignedInAsync(HttpMethod.Get, AdminReport, token);

    /// <summary>A signed-in moderator with the required consents and no factor yet.</summary>
    private async Task<StaffMember> StaffAsync(AuthTestHost host, string role = "MODERATOR")
    {
        var phone = AuthTestHost.NewPhone();
        var signedIn = await host.SignInWithConsentsAsync(phone);
        var staff = new StaffMember(UserIdOf(signedIn), phone, AuthTestHost.AccessTokenOf(signedIn),
            AuthTestHost.RefreshTokenOf(signedIn));
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(
            "INSERT INTO identity.role_assignments (id, user_id, role) VALUES (@id, @UserId, @role)",
            new { id = Guid.CreateVersion7(), staff.UserId, role });
        return staff;
    }

    private async Task<Guid> FactorIdAsync(Guid userId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<Guid>(
            "SELECT id FROM identity.staff_factors WHERE user_id = @userId ORDER BY created_at DESC LIMIT 1",
            new { userId });
    }

    private sealed record StaffMember(Guid UserId, string Phone, string Token, string RefreshToken);
}
