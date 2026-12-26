using System.Net;
using Dapper;
using ItsNearby.Modules.Identity;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-115 (design §3.1; security review S-2): the browser that confirmed the file with a code downloads it for a while.
/// Whoever finds a browser open later, or has another session, needs a code of their own.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class DataFileDownloadTests(PostgresFixture database)
{
    [Fact]
    public async Task The_browser_that_confirmed_it_needs_no_other_code_for_15_minutes()
    {
        await using var host = Host();
        var (phone, token) = await SignInAsync(host);
        var fileId = await FileAsync(host, phone, token);
        host.Clock.Advance(TimeSpan.FromMinutes(15) - TimeSpan.FromSeconds(1));
        var soon = await DownloadAsync(host, token, fileId);
        host.Clock.Advance(TimeSpan.FromSeconds(1));
        var later = await DownloadAsync(host, token, fileId);

        Assert.Equal(HttpStatusCode.OK, soon.StatusCode);
        Assert.Equal((HttpStatusCode.Forbidden, "step_up_required"),
            (later.StatusCode, await AuthTestHost.ErrorCodeOf(later)));
        // Audited once: the refused one gave nothing.
        Assert.Equal(["DATA_EXPORT_REQUESTED PRIVACY USER", "DATA_EXPORT_DOWNLOADED PRIVACY USER"],
            await TestAudit.RowsAboutAsync(database.DataSource, fileId.ToString()));
    }

    [Fact]
    public async Task Another_session_needs_its_own_code_which_then_serves_it_for_a_while()
    {
        await using var host = Host();
        var (phone, token) = await SignInAsync(host);
        var fileId = await FileAsync(host, phone, token);
        var other = AuthTestHost.AccessTokenOf(await host.SignInAsync(phone));

        var without = await DownloadAsync(host, other, fileId);
        var wrong = await DownloadAsync(host, other, fileId,
            await host.GrantStepUpAsync(phone, other, "ACCOUNT_DELETION"));
        var with = await DownloadAsync(host, other, fileId, await host.GrantStepUpAsync(phone, other, "DATA_EXPORT"));
        var again = await DownloadAsync(host, other, fileId);

        Assert.Equal([HttpStatusCode.Forbidden, HttpStatusCode.Forbidden, HttpStatusCode.OK, HttpStatusCode.OK],
            new[] { without, wrong, with, again }.Select(response => response.StatusCode));
    }

    [Fact]
    public async Task Asking_for_the_file_again_makes_it_this_browsers_to_download()
    {
        // The open request is the first browser's; the second confirmed it with a code too.
        await using var host = Host();
        var (phone, token) = await SignInAsync(host);
        var fileId = await RequestAsync(host, phone, token);
        var other = AuthTestHost.AccessTokenOf(await host.SignInAsync(phone));
        var same = await RequestAsync(host, phone, other);
        await FinishAsync(host, fileId);

        var download = await DownloadAsync(host, other, fileId);

        Assert.Equal((fileId, HttpStatusCode.OK), (same, download.StatusCode));
    }

    private AuthTestHost Host() => new(database, settings: new Dictionary<string, string?>
    {
        ["Identity:Otp:SendsPerPhonePerHour"] = "50",
        ["Identity:Otp:SendsPerPhonePerDay"] = "50",
        ["RateLimiting:Guest:BurstRequests"] = "500",
        ["RateLimiting:SignedIn:BurstRequests"] = "500"
    });

    private static async Task<(string Phone, string Token)> SignInAsync(AuthTestHost host)
    {
        var phone = AuthTestHost.NewPhone();
        return (phone, AuthTestHost.AccessTokenOf(await host.SignInAsync(phone)));
    }

    private async Task<Guid> FileAsync(AuthTestHost host, string phone, string token)
    {
        var fileId = await RequestAsync(host, phone, token);
        await FinishAsync(host, fileId);
        return fileId;
    }

    private static async Task<Guid> RequestAsync(AuthTestHost host, string phone, string token)
    {
        var response = await host.SendSignedInAsync(HttpMethod.Post, "/v1/me/deletion-requests", token,
            new { kind = DeletionKinds.DataExport }, new Dictionary<string, string>
            {
                ["Idempotency-Key"] = Guid.CreateVersion7().ToString(),
                ["X-Step-Up-Token"] = await host.GrantStepUpAsync(phone, token, "DATA_EXPORT")
            });
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        return (await AuthTestHost.ReadJsonAsync(response)).GetProperty("id").GetGuid();
    }

    /// <summary>The worker's part, as it leaves the request and its file.</summary>
    private async Task FinishAsync(AuthTestHost host, Guid requestId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            UPDATE identity.deletion_requests SET status = 'COMPLETED', completed_at = now() WHERE id = @requestId;
            INSERT INTO identity.data_exports (request_id, user_id, content, created_at, expires_at)
            SELECT id, user_id, '{}', now(), @expiresAt FROM identity.deletion_requests WHERE id = @requestId;
            """, new { requestId, expiresAt = host.Clock.UtcNow.AddDays(7) });
    }

    private static Task<HttpResponseMessage> DownloadAsync(AuthTestHost host, string token, Guid fileId,
        string? grant = null) =>
        host.SendSignedInAsync(HttpMethod.Get, $"/v1/me/data-exports/{fileId}", token, body: null,
            grant is null ? null : new Dictionary<string, string> { ["X-Step-Up-Token"] = grant });
}
