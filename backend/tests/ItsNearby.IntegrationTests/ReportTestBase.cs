using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// What the tests of reports share (ST-071): a public shop, people who report it, and its owner's and the staff's
/// calls. A host without a client address tells people apart by their device alone, as a test that needs several people
/// wants.
/// </summary>
public abstract class ReportTestBase(PostgresFixture database) : OfferApiTestBase(database)
{
    protected const string Reports = "/v1/reports";
    protected const string ShopPath = "/v1/provider/reports";
    protected const string StaffPath = "/v1/admin/reports";
    protected const string Fraud = "SUSPICIOUS_BEHAVIOR";
    protected const string Words = "They took money and never came.";

    protected static string NewDevice() => Guid.NewGuid().ToString();

    private protected ProviderApiTestHost Host(params (string Key, string Value)[] settings) =>
        new(Database, settings.ToDictionary(setting => $"Trust:Reports:{setting.Key}",
            setting => (string?)setting.Value));

    private protected static Task<HttpResponseMessage> ReportAsync(ProviderApiTestHost host, object body,
        string? device = null, string? accessToken = null) =>
        host.Auth.SendSignedInAsync(HttpMethod.Post, Reports, accessToken, body,
            device is null ? null : new Dictionary<string, string> { ["X-Device-Id"] = device });

    /// <summary>A report that must be taken; whether the shop is asked.</summary>
    private protected static async Task<bool> ReportedAsync(ProviderApiTestHost host, Guid branchId,
        string reason = "WRONG_PHONE", string? details = null, string? device = null, Guid? offerId = null)
    {
        var taken = await ReportAsync(host, new { branchId, offerId, reason, details }, device ?? NewDevice());
        Assert.Equal(HttpStatusCode.Accepted, taken.StatusCode);
        return (await ProviderApiTestHost.JsonAsync(taken)).GetProperty("isShopAsked").GetBoolean();
    }

    /// <summary>The latest case about the shop, or about an item of it, for a reason.</summary>
    protected async Task<Guid> CaseOfAsync(Guid subjectId, string reason = "WRONG_PHONE")
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<Guid>("""
            SELECT id FROM trust.report_cases WHERE subject_id = @subjectId AND reason = @reason
            ORDER BY created_at DESC, id DESC LIMIT 1
            """, new { subjectId, reason });
    }

    /// <summary>As if the shop's three days had passed: the sessions of a test wouldn't outlive a moved
    /// clock.</summary>
    protected Task PassShopsDaysAsync(Guid caseId) => ExecuteAsync("""
        UPDATE trust.report_cases SET shop_asked_at = shop_asked_at - interval '4 days',
            staff_from = staff_from - interval '4 days', staff_due_at = staff_due_at - interval '4 days'
        WHERE id = @caseId
        """, new { caseId });

    private protected static async Task<List<JsonElement>> ShopReportsAsync(ProviderApiTestHost host, string token,
        Guid businessId)
    {
        var listed = await host.SendAsync(HttpMethod.Get, $"{ShopPath}?businessId={businessId}", token);
        Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
        return [.. (await ProviderApiTestHost.JsonAsync(listed)).GetProperty("items").EnumerateArray()];
    }

    /// <summary>The shop's answer, at the version the case has now unless one is given; "" sends none.</summary>
    private protected async Task<HttpResponseMessage> AnswerAsync(ProviderApiTestHost host, string token, Guid caseId,
        string? answer, string? version = null) =>
        await host.SendAsync(HttpMethod.Post, $"{ShopPath}/{caseId}/response", token, new { answer },
            await VersionOfAsync(caseId, version));

    private protected async Task AnsweredAsync(ProviderApiTestHost host, string token, Guid caseId, string answer) =>
        Assert.Equal(HttpStatusCode.NoContent, (await AnswerAsync(host, token, caseId, answer)).StatusCode);

    private protected async Task<HttpResponseMessage> StaffActAsync(ProviderApiTestHost host, string token,
        Guid caseId, string action, object? body = null, string? version = null) =>
        await host.SendAsync(HttpMethod.Post, $"{StaffPath}/{caseId}/{action}", token, body ?? new { },
            await VersionOfAsync(caseId, version));

    private protected static async Task<JsonElement> StaffReadAsync(ProviderApiTestHost host, string token, Guid caseId)
    {
        var read = await host.SendAsync(HttpMethod.Get, $"{StaffPath}/{caseId}", token);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        return await ProviderApiTestHost.JsonAsync(read);
    }

    private async Task<Dictionary<string, string>?> VersionOfAsync(Guid caseId, string? version) => version == ""
        ? null
        : new Dictionary<string, string>
        {
            ["If-Match"] = $"\"{version ?? (await ScalarAsync<int>(
                "SELECT coalesce((SELECT version FROM trust.report_cases WHERE id = @caseId), 1)", new { caseId }))
                .ToString()}\""
        };

    private protected Task SuspendAsync(Guid businessId) =>
        ExecuteAsync(Suspensions.OfBusiness, new { id = businessId });
}
