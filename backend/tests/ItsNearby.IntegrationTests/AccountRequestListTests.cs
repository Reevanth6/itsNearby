using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Modules.Identity;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-115 (design §3.1, §3.2): a person finds their file again while it can be downloaded, and the only platform admin
/// can't leave the platform without one (A-11).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AccountRequestListTests(PostgresFixture database) : IAsyncLifetime
{
    private const string Requests = "/v1/me/deletion-requests";

    private readonly List<Guid> adminsSetAside = [];

    // Admins that other tests made: this class counts them, so they step aside meanwhile.
    public async Task InitializeAsync()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        adminsSetAside.AddRange(await connection.QueryAsync<Guid>("""
            UPDATE identity.role_assignments SET status = 'REVOKED'
            WHERE role = 'PLATFORM_ADMIN' AND status = 'ACTIVE' RETURNING id
            """));
    }

    public async Task DisposeAsync()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            UPDATE identity.role_assignments SET status = 'REVOKED' WHERE role = 'PLATFORM_ADMIN' AND status = 'ACTIVE';
            UPDATE identity.role_assignments SET status = 'ACTIVE' WHERE id = ANY(@ids);
            """, new { ids = adminsSetAside.ToArray() });
    }

    [Fact]
    public async Task A_file_is_named_while_it_can_be_downloaded_and_a_deletion_never_is()
    {
        await using var host = Host();
        var (phone, token, userId) = await SignInAsync(host);
        var first = await RequestAsync(host, phone, token, DeletionKinds.DataExport);
        var fileId = first.GetProperty("id").GetGuid();
        var preparing = Assert.Single(await ListAsync(host, token));
        await FinishAsync(fileId, userId, host.Clock.UtcNow.AddDays(7));

        var ready = Assert.Single(await ListAsync(host, token));
        host.Clock.Advance(TimeSpan.FromSeconds(1));
        await RequestAsync(host, phone, token, DeletionKinds.AccountDeletion);
        await ExecuteAsync("UPDATE identity.data_exports SET expires_at = @now WHERE request_id = @fileId",
            new { fileId, now = host.Clock.UtcNow });
        var later = await ListAsync(host, token);

        Assert.Equal(("DATA_EXPORT", "REQUESTED", JsonValueKind.Null), Said(preparing));
        Assert.Equal("COMPLETED", ready.GetProperty("status").GetString());
        Assert.Equal(fileId, ready.GetProperty("fileId").GetGuid());
        Assert.Equal(JsonValueKind.String, ready.GetProperty("readyUntil").ValueKind);
        Assert.Equal([("ACCOUNT_DELETION", "REQUESTED", JsonValueKind.Null),
            ("DATA_EXPORT", "COMPLETED", JsonValueKind.Null)], later.Select(Said));
    }

    [Fact]
    public async Task Nobody_sees_another_persons_requests()
    {
        await using var host = Host();
        var (phone, token, _) = await SignInAsync(host);
        await RequestAsync(host, phone, token, DeletionKinds.DataExport);
        var (_, other, _) = await SignInAsync(host);

        Assert.Empty(await ListAsync(host, other));
    }

    [Fact]
    public async Task The_only_platform_admin_hands_over_first()
    {
        await using var host = Host();
        var (phone, token, userId) = await SignInAsync(host);
        await MakeAdminAsync(userId);

        var refused = await SendAsync(host, phone, token, DeletionKinds.AccountDeletion);
        var file = await SendAsync(host, phone, token, DeletionKinds.DataExport);
        var (otherPhone, otherToken, otherId) = await SignInAsync(host);
        await MakeAdminAsync(otherId);
        var allowed = await SendAsync(host, phone, token, DeletionKinds.AccountDeletion);
        // The first is on their way out, so the second is the last one now.
        var second = await SendAsync(host, otherPhone, otherToken, DeletionKinds.AccountDeletion);

        Assert.Equal((HttpStatusCode.Conflict, "last_platform_admin"),
            (refused.StatusCode, await AuthTestHost.ErrorCodeOf(refused)));
        Assert.Equal((HttpStatusCode.Accepted, HttpStatusCode.Accepted, HttpStatusCode.Conflict),
            (file.StatusCode, allowed.StatusCode, second.StatusCode));
    }

    private AuthTestHost Host() => new(database, settings: new Dictionary<string, string?>
    {
        ["Identity:Otp:SendsPerPhonePerHour"] = "50",
        ["Identity:Otp:SendsPerPhonePerDay"] = "50",
        ["RateLimiting:Guest:BurstRequests"] = "500",
        ["RateLimiting:SignedIn:BurstRequests"] = "500"
    });

    private static async Task<(string Phone, string Token, Guid UserId)> SignInAsync(AuthTestHost host)
    {
        var phone = AuthTestHost.NewPhone();
        var signedIn = await host.SignInAsync(phone);
        return (phone, AuthTestHost.AccessTokenOf(signedIn), signedIn.GetProperty("user").GetProperty("id").GetGuid());
    }

    private static (string?, string?, JsonValueKind) Said(JsonElement request) =>
        (request.GetProperty("kind").GetString(), request.GetProperty("status").GetString(),
            request.GetProperty("fileId").ValueKind);

    private static async Task<List<JsonElement>> ListAsync(AuthTestHost host, string token)
    {
        var response = await host.SendSignedInAsync(HttpMethod.Get, Requests, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await AuthTestHost.ReadJsonAsync(response)).GetProperty("items").EnumerateArray().ToList();
    }

    private static async Task<JsonElement> RequestAsync(AuthTestHost host, string phone, string token, string kind)
    {
        var response = await SendAsync(host, phone, token, kind);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return await AuthTestHost.ReadJsonAsync(response);
    }

    private static async Task<HttpResponseMessage> SendAsync(AuthTestHost host, string phone, string token, string kind)
    {
        var grant = await host.GrantStepUpAsync(phone, token, DeletionKinds.StepUpPurposeByKind[kind]);
        return await host.SendSignedInAsync(HttpMethod.Post, Requests, token, new { kind },
            new Dictionary<string, string>
            {
                ["Idempotency-Key"] = Guid.CreateVersion7().ToString(), ["X-Step-Up-Token"] = grant
            });
    }

    /// <summary>The worker's part, as it leaves the request and its file.</summary>
    private Task FinishAsync(Guid requestId, Guid userId, DateTimeOffset expiresAt) => ExecuteAsync("""
        UPDATE identity.deletion_requests SET status = 'COMPLETED', completed_at = now() WHERE id = @requestId;
        INSERT INTO identity.data_exports (request_id, user_id, content_ciphertext, key_version, created_at, expires_at)
        VALUES (@requestId, @userId, '\x00'::bytea, 1, now(), @expiresAt);
        """, new { requestId, userId, expiresAt });

    private Task MakeAdminAsync(Guid userId) => ExecuteAsync(
        "INSERT INTO identity.role_assignments (id, user_id, role) VALUES (@id, @userId, 'PLATFORM_ADMIN')",
        new { id = Guid.CreateVersion7(), userId });

    private async Task ExecuteAsync(string sql, object parameters)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, parameters);
    }
}
