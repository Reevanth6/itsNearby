using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-011 deletion and export requests: API-10.10 (step-up, Idem), ID-05.1 (fresh OTP, 30-day deadline), ID-05.3,
/// EVT-04, and the Idempotency-Key rules API-03.1–03.3 on this first Idem endpoint.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AccountDeletionRequestTests(PostgresFixture database)
{
    private const string Path = "/v1/me/deletion-requests";

    // Several step-up codes per test: lift the per-phone send limits and the guest bucket for these tests only.
    private static readonly Dictionary<string, string?> Settings = new()
    {
        ["Identity:Otp:SendsPerPhonePerHour"] = "50",
        ["Identity:Otp:SendsPerPhonePerDay"] = "50",
        ["RateLimiting:Guest:BurstRequests"] = "500",
        ["RateLimiting:SignedIn:BurstRequests"] = "500"
    };

    [Fact]
    public async Task A_confirmed_deletion_request_is_accepted_with_a_30_day_deadline_and_published()
    {
        await using var host = new AuthTestHost(database, settings: Settings);
        var (phone, signedIn) = await SignInAsync(host);
        var grant = await host.GrantStepUpAsync(phone, AccessToken(signedIn), StepUpPurposes.AccountDeletion);

        var response = await RequestAsync(host, signedIn, "ACCOUNT_DELETION", NewKey(), grant);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var request = await AuthTestHost.ReadJsonAsync(response);
        Assert.Equal("ACCOUNT_DELETION", request.GetProperty("kind").GetString());
        Assert.Equal("REQUESTED", request.GetProperty("status").GetString());
        Assert.Equal(0, request.GetProperty("blockers").GetArrayLength());
        var requestedAt = request.GetProperty("requestedAt").GetDateTimeOffset();
        Assert.Equal(TimeSpan.FromDays(30), request.GetProperty("dueBy").GetDateTimeOffset() - requestedAt);
        var payload = Assert.Single(await DeletionEventsAsync(UserIdOf(signedIn)));
        Assert.Contains(request.GetProperty("id").GetGuid().ToString(), payload);
        Assert.DoesNotContain(phone[3..], payload); // ARC-09.1: ids only
    }

    [Fact]
    public async Task Without_a_step_up_grant_the_request_is_403_and_the_key_can_be_used_again()
    {
        await using var host = new AuthTestHost(database, settings: Settings);
        var (phone, signedIn) = await SignInAsync(host);
        var key = NewKey();

        var refused = await RequestAsync(host, signedIn, "ACCOUNT_DELETION", key, stepUpToken: null);
        var grant = await host.GrantStepUpAsync(phone, AccessToken(signedIn), StepUpPurposes.AccountDeletion);
        var retried = await RequestAsync(host, signedIn, "ACCOUNT_DELETION", key, grant);

        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("step_up_required", await AuthTestHost.ErrorCodeOf(refused));
        Assert.Equal(HttpStatusCode.Accepted, retried.StatusCode);
    }

    [Fact]
    public async Task An_export_grant_cannot_delete_the_account_but_can_request_the_export()
    {
        // A grant works for one purpose only (01 §1.3); an export publishes no deletion event.
        await using var host = new AuthTestHost(database, settings: Settings);
        var (phone, signedIn) = await SignInAsync(host);
        var exportGrant = await host.GrantStepUpAsync(phone, AccessToken(signedIn), StepUpPurposes.DataExport);

        var deletion = await RequestAsync(host, signedIn, "ACCOUNT_DELETION", NewKey(), exportGrant);
        var export = await RequestAsync(host, signedIn, "DATA_EXPORT", NewKey(), exportGrant);

        Assert.Equal(HttpStatusCode.Forbidden, deletion.StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, export.StatusCode);
        Assert.Equal("DATA_EXPORT", (await AuthTestHost.ReadJsonAsync(export)).GetProperty("kind").GetString());
        Assert.Empty(await DeletionEventsAsync(UserIdOf(signedIn)));
    }

    [Fact]
    public async Task Asking_again_returns_the_open_request_and_publishes_nothing_new()
    {
        await using var host = new AuthTestHost(database, settings: Settings);
        var (phone, signedIn) = await SignInAsync(host);
        var first = await RequestAsync(host, signedIn, "ACCOUNT_DELETION", NewKey(),
            await host.GrantStepUpAsync(phone, AccessToken(signedIn), StepUpPurposes.AccountDeletion));
        host.Clock.Advance(TimeSpan.FromMinutes(1));

        var second = await RequestAsync(host, signedIn, "ACCOUNT_DELETION", NewKey(),
            await host.GrantStepUpAsync(phone, AccessToken(signedIn), StepUpPurposes.AccountDeletion));

        Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);
        Assert.Equal((await AuthTestHost.ReadJsonAsync(first)).GetProperty("id").GetGuid(),
            (await AuthTestHost.ReadJsonAsync(second)).GetProperty("id").GetGuid());
        Assert.Single(await DeletionEventsAsync(UserIdOf(signedIn)));
    }

    [Fact]
    public async Task A_replay_with_the_same_key_returns_the_stored_answer_without_a_new_grant()
    {
        // API-03.2: a retry after a lost response must not need a second confirmation code.
        await using var host = new AuthTestHost(database, settings: Settings);
        var (phone, signedIn) = await SignInAsync(host);
        var key = NewKey();
        var first = await RequestAsync(host, signedIn, "ACCOUNT_DELETION", key,
            await host.GrantStepUpAsync(phone, AccessToken(signedIn), StepUpPurposes.AccountDeletion));

        var replay = await RequestAsync(host, signedIn, "ACCOUNT_DELETION", key, stepUpToken: null);

        Assert.Equal(HttpStatusCode.Accepted, replay.StatusCode);
        Assert.Equal("true", replay.Headers.GetValues("Idempotent-Replayed").Single());
        // The same JSON value; jsonb storage may change spacing and property order.
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(await first.Content.ReadAsStringAsync()),
            JsonNode.Parse(await replay.Content.ReadAsStringAsync())));
        Assert.Equal("application/json", replay.Content.Headers.ContentType?.MediaType);
        Assert.False(first.Headers.Contains("Idempotent-Replayed"));
    }

    [Fact]
    public async Task The_same_key_with_a_different_request_is_409_idempotency_key_reused()
    {
        await using var host = new AuthTestHost(database, settings: Settings);
        var (phone, signedIn) = await SignInAsync(host);
        var key = NewKey();
        await RequestAsync(host, signedIn, "ACCOUNT_DELETION", key,
            await host.GrantStepUpAsync(phone, AccessToken(signedIn), StepUpPurposes.AccountDeletion));

        var response = await RequestAsync(host, signedIn, "DATA_EXPORT", key, stepUpToken: null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("idempotency_key_reused", await AuthTestHost.ErrorCodeOf(response));
    }

    [Fact]
    public async Task A_duplicate_while_the_first_request_is_running_is_409_idempotency_in_progress()
    {
        await using var host = new AuthTestHost(database, settings: Settings);
        var (_, signedIn) = await SignInAsync(host);
        var key = NewKey();
        // The first request's claim, as the filter stores it while that request runs.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO platform.idempotency_keys (scope, key, method, path, request_hash, status, expires_at)
            VALUES (@scope, @key, 'POST', @path, @hash, 'IN_PROGRESS', now() + interval '1 day')
            """, new
        {
            scope = UserIdOf(signedIn).ToString(), key, path = Path, hash = HashOf(Body("ACCOUNT_DELETION"))
        });

        var response = await RequestAsync(host, signedIn, "ACCOUNT_DELETION", key, stepUpToken: null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("idempotency_in_progress", await AuthTestHost.ErrorCodeOf(response));
    }

    [Fact]
    public async Task Keys_belong_to_one_user_and_expire_after_24_hours()
    {
        await using var host = new AuthTestHost(database, settings: Settings);
        var (phone, signedIn) = await SignInAsync(host);
        var (_, otherUser) = await SignInAsync(host);
        var key = NewKey();
        await RequestAsync(host, signedIn, "ACCOUNT_DELETION", key,
            await host.GrantStepUpAsync(phone, AccessToken(signedIn), StepUpPurposes.AccountDeletion));

        var otherUsersRequest = await RequestAsync(host, otherUser, "ACCOUNT_DELETION", key, stepUpToken: null);
        host.Clock.Advance(Idempotency24Hours);
        var afterExpiry = await RequestAsync(host, signedIn, "ACCOUNT_DELETION", key, stepUpToken: null);

        // Neither is a replay of the first answer: both need their own step-up.
        Assert.Equal("step_up_required", await AuthTestHost.ErrorCodeOf(otherUsersRequest));
        Assert.Equal("step_up_required", await AuthTestHost.ErrorCodeOf(afterExpiry));
    }

    public static TheoryData<string?> MalformedKeys =>
    [
        null,
        new string('k', Idempotency.MinimumKeyLength - 1),
        new string('k', Idempotency.MaximumKeyLength + 1)
    ];

    [Theory]
    [MemberData(nameof(MalformedKeys))]
    public async Task A_missing_or_malformed_key_is_400(string? key)
    {
        // API-03.1
        await using var host = new AuthTestHost(database, settings: Settings);
        var (_, signedIn) = await SignInAsync(host);

        var response = await RequestAsync(host, signedIn, "ACCOUNT_DELETION", key, stepUpToken: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var detail = (await AuthTestHost.ReadJsonAsync(response)).GetProperty("detail").GetString();
        Assert.Contains("Idempotency-Key", detail);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("EVERYTHING")]
    public async Task An_unknown_kind_is_400(string? kind)
    {
        await using var host = new AuthTestHost(database, settings: Settings);
        var (_, signedIn) = await SignInAsync(host);

        var response = await RequestAsync(host, signedIn, kind, NewKey(), stepUpToken: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation_failed", await AuthTestHost.ErrorCodeOf(response));
    }

    [Fact]
    public async Task A_guest_cannot_request_deletion()
    {
        await using var host = new AuthTestHost(database, settings: Settings);

        var response = await host.SendSignedInAsync(HttpMethod.Post, Path, accessToken: null,
            new { kind = "ACCOUNT_DELETION" }, new Dictionary<string, string> { ["Idempotency-Key"] = NewKey() });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static readonly TimeSpan Idempotency24Hours = TimeSpan.FromHours(24);

    private static string NewKey() => Guid.CreateVersion7().ToString();

    private static string Body(string? kind) => JsonSerializer.Serialize(new { kind });

    /// <summary>The filter's request hash: SHA-256 of "METHOD path\n" and the body bytes (API-03.2).</summary>
    private static byte[] HashOf(string body) =>
        SHA256.HashData([.. Encoding.UTF8.GetBytes($"POST {Path}\n"), .. Encoding.UTF8.GetBytes(body)]);

    /// <summary>Sends the exact body bytes, so the request hash is predictable.</summary>
    private static Task<HttpResponseMessage> RequestAsync(AuthTestHost host, JsonElement signedIn, string? kind,
        string? key, string? stepUpToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Path)
        {
            Content = new StringContent(Body(kind), Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new("Bearer", AccessToken(signedIn));
        if (key is not null) request.Headers.Add("Idempotency-Key", key);
        if (stepUpToken is not null) request.Headers.Add("X-Step-Up-Token", stepUpToken);
        return host.Client.SendAsync(request);
    }

    private async Task<List<string>> DeletionEventsAsync(Guid userId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<string>(
            "SELECT payload::text FROM platform.outbox_events WHERE type = @type AND aggregate_id = @userId",
            new { type = IdentityEvents.AccountDeletionRequested, userId })).ToList();
    }

    private static async Task<(string Phone, JsonElement SignedIn)> SignInAsync(AuthTestHost host)
    {
        var phone = AuthTestHost.NewPhone();
        return (phone, await host.SignInAsync(phone));
    }

    private static string AccessToken(JsonElement signedIn) => AuthTestHost.AccessTokenOf(signedIn);

    private static Guid UserIdOf(JsonElement signedIn) => signedIn.GetProperty("user").GetProperty("id").GetGuid();
}
