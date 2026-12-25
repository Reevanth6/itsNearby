using System.Net;
using System.Text;
using System.Text.Json;
using Dapper;
using ItsNearby.Modules.Identity.Contracts;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-090 slice 2a: Identity's privileged actions write their audit row in the same transaction (ARC-05.1,
/// OPS-01.1, DEC-038: security events only, no sign-in of ordinary users).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class IdentityAuditTests(PostgresFixture database)
{
    private static readonly Dictionary<string, string?> Settings = new()
    {
        ["Identity:Otp:SendsPerPhonePerHour"] = "50",
        ["Identity:Otp:SendsPerPhonePerDay"] = "50",
        ["RateLimiting:Guest:BurstRequests"] = "500",
        ["RateLimiting:SignedIn:BurstRequests"] = "500"
    };

    [Fact]
    public async Task A_granted_step_up_is_audited_as_a_security_event_of_the_user()
    {
        await using var host = new AuthTestHost(database,
            new TestHostOverrides(ClientIpAddress: IPAddress.Parse("203.0.113.9")), Settings);
        var phone = AuthTestHost.NewPhone();
        var signedIn = await host.SignInAsync(phone);

        await host.GrantStepUpAsync(phone, AuthTestHost.AccessTokenOf(signedIn), StepUpPurposes.DataExport);

        var row = Assert.Single(await AuditRowsAsync(UserIdOf(signedIn)));
        Assert.Equal(("AUTH_STEPUP", "SECURITY", "SESSION", "USER"),
            (row.Action, row.Category, row.TargetType, row.ActorType));
        Assert.Contains(StepUpPurposes.DataExport, row.Diff);
        // OPS-01.1: hashed the way Identity hashes the session's IP, so the two can be matched, never the address.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var sessionIpHash = await connection.QuerySingleAsync<byte[]>(
            "SELECT ip_hash FROM identity.sessions WHERE user_id = @userId", new { userId = UserIdOf(signedIn) });
        Assert.NotNull(row.IpHash);
        Assert.Equal(sessionIpHash, row.IpHash);
    }

    [Fact]
    public async Task Signing_out_another_device_is_audited_once_and_an_unknown_device_is_not()
    {
        await using var host = new AuthTestHost(database);
        var phone = AuthTestHost.NewPhone();
        await host.SignInAsync(phone);
        var laptop = await host.SignInAsync(phone);
        var other = (await AuthTestHost.ReadJsonAsync(await host.SendSignedInAsync(HttpMethod.Get,
                "/v1/me/sessions", AuthTestHost.AccessTokenOf(laptop))))
            .GetProperty("items").EnumerateArray().Single(device => !device.GetProperty("current").GetBoolean());

        await SignOutAsync(host, laptop, other.GetProperty("id").GetGuid());
        await SignOutAsync(host, laptop, Guid.CreateVersion7());

        var row = Assert.Single(await AuditRowsAsync(UserIdOf(laptop)));
        Assert.Equal(("SESSION_REVOKED", "SESSION_FAMILY", "SIGNED_OUT_FROM_SESSION_LIST"),
            (row.Action, row.TargetType, row.ReasonCode));
    }

    [Fact]
    public async Task Reusing_a_rotated_refresh_token_audits_the_revoked_family()
    {
        await using var host = new AuthTestHost(database);
        var signedIn = await host.SignInAsync(AuthTestHost.NewPhone());
        Assert.Equal(HttpStatusCode.OK,
            (await host.RefreshAsync(AuthTestHost.RefreshTokenOf(signedIn))).StatusCode);

        await host.RefreshAsync(AuthTestHost.RefreshTokenOf(signedIn));

        var row = Assert.Single(await AuditRowsAsync(UserIdOf(signedIn)));
        Assert.Equal(("SESSION_REVOKED", "SECURITY", "REFRESH_REUSE"), (row.Action, row.Category, row.ReasonCode));
    }

    [Theory]
    [InlineData("ACCOUNT_DELETION", StepUpPurposes.AccountDeletion, "ACCOUNT_DELETION_REQUESTED")]
    [InlineData("DATA_EXPORT", StepUpPurposes.DataExport, "DATA_EXPORT_REQUESTED")]
    public async Task A_new_deletion_or_export_request_is_audited_once_and_a_replay_adds_nothing(string kind,
        string purpose, string action)
    {
        await using var host = new AuthTestHost(database, settings: Settings);
        var phone = AuthTestHost.NewPhone();
        var signedIn = await host.SignInAsync(phone);
        var grant = await host.GrantStepUpAsync(phone, AuthTestHost.AccessTokenOf(signedIn), purpose);
        var key = Guid.CreateVersion7().ToString();

        Assert.Equal(HttpStatusCode.Accepted, (await RequestAsync(host, signedIn, kind, key, grant)).StatusCode);
        await RequestAsync(host, signedIn, kind, key, grant);

        var rows = (await AuditRowsAsync(UserIdOf(signedIn))).Where(row => row.Action == action).ToList();
        var row = Assert.Single(rows);
        Assert.Equal(("PRIVACY", "DELETION_REQUEST"), (row.Category, row.TargetType));
    }

    private static Task<HttpResponseMessage> SignOutAsync(AuthTestHost host, JsonElement signedIn, Guid id) =>
        host.SendSignedInAsync(HttpMethod.Delete, $"/v1/me/sessions/{id}", AuthTestHost.AccessTokenOf(signedIn));

    private static Task<HttpResponseMessage> RequestAsync(AuthTestHost host, JsonElement signedIn, string kind,
        string key, string grant)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/v1/me/deletion-requests")
        {
            Content = new StringContent(JsonSerializer.Serialize(new { kind }), Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new("Bearer", AuthTestHost.AccessTokenOf(signedIn));
        request.Headers.Add("Idempotency-Key", key);
        request.Headers.Add("X-Step-Up-Token", grant);
        return host.Client.SendAsync(request);
    }

    private static Guid UserIdOf(JsonElement signedIn) => signedIn.GetProperty("user").GetProperty("id").GetGuid();

    private async Task<List<AuditRow>> AuditRowsAsync(Guid actorId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<AuditRow>(
            """
            SELECT action, category, target_type AS targetType, actor_type AS actorType,
                   reason_code AS reasonCode, diff::text AS diff, ip_hash AS ipHash
            FROM admin.audit_events WHERE actor_id = @actorId ORDER BY occurred_at
            """, new { actorId })).ToList();
    }

    private sealed record AuditRow(string Action, string Category, string TargetType, string ActorType,
        string? ReasonCode, string? Diff, byte[]? IpHash);
}
