using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice a2: what the dashboard's write tests share (API-40.10, API-40.11, API-40.12, API-40.15; design §14):
/// the paths, the callers each route must answer 404 (security review ST-053 S-2), and the rows a write leaves.
/// </summary>
public abstract class ProviderDashboardWriteTestBase(PostgresFixture database) : ProviderDashboardTestBase(database)
{
    protected static string HoursPath(Guid branchId) => $"{Branches}/{branchId}/hours";

    protected static string SpecialHoursPath(Guid branchId) => $"{Branches}/{branchId}/special-hours";

    protected static string LiveStatusPath(Guid branchId) => $"{Branches}/{branchId}/live-status";

    protected static string OperationalStatusPath(Guid businessId) =>
        $"/v1/provider/businesses/{businessId}/operational-status";

    protected static object Interval(string kind, int day, string opensAt, string closesAt) =>
        new { scheduleKind = kind, dayOfWeek = day, opensAt, closesAt };

    protected static Dictionary<string, string> IfMatch(int version) => new() { ["If-Match"] = $"\"{version}\"" };

    private protected static Task<HttpResponseMessage> PutHoursAsync(ProviderApiTestHost host, string token,
        Guid branchId, int version, params object[] regular) =>
        host.SendAsync(HttpMethod.Put, HoursPath(branchId), token, new { regular }, IfMatch(version));

    private protected static Task<HttpResponseMessage> AddSpecialAsync(ProviderApiTestHost host, string token,
        Guid branchId, object body) => host.PostAsync(SpecialHoursPath(branchId), token, body);

    protected static object Closed(DateOnly from, DateOnly to, string? note = null) =>
        new { dateFrom = $"{from:yyyy-MM-dd}", dateTo = $"{to:yyyy-MM-dd}", kind = "CLOSED", note };

    /// <summary>
    /// API-40.12 PUT with a fresh Idempotency-Key (ST-054 design §9.2 item 1), and the extra headers given (If-Match).
    /// </summary>
    private protected static Task<HttpResponseMessage> SetLiveAsync(ProviderApiTestHost host, string token,
        Guid branchId, object body, IReadOnlyDictionary<string, string>? headers = null)
    {
        var sent = new Dictionary<string, string>(headers ?? new Dictionary<string, string>())
        {
            ["Idempotency-Key"] = Guid.NewGuid().ToString()
        };
        return host.SendAsync(HttpMethod.Put, LiveStatusPath(branchId), token, body, sent);
    }

    private protected static Task<HttpResponseMessage> SetOperationalAsync(ProviderApiTestHost host, string token,
        Guid businessId, int version, object body) =>
        host.SendAsync(HttpMethod.Post, OperationalStatusPath(businessId), token, body, IfMatch(version));

    /// <summary>A ready branch of a business someone manages (D037), as a claim approval leaves it.</summary>
    private protected async Task<ReadyBranch> ManagedBranchAsync(ProviderApiTestHost host)
    {
        var ready = await ReadyBranchAsync(host);
        await SetManagementAsync(ready.BusinessId, "MANAGED");
        return ready;
    }

    protected async Task<int> BusinessVersionAsync(Guid businessId) =>
        await ScalarAsync<int>("SELECT version FROM provider.businesses WHERE id = @id", businessId);

    protected async Task<int> BranchVersionAsync(Guid branchId) =>
        await ScalarAsync<int>("SELECT version FROM provider.branches WHERE id = @id", branchId);

    /// <summary>
    /// The callers who may not write this branch's schedule, each with a token: another business's owner, the manager
    /// of a sibling branch, the branch's catalog editor, and a customer with no role.
    /// </summary>
    private protected async Task<IReadOnlyList<string>> OutsidersAsync(ProviderApiTestHost host, ReadyBranch ready)
    {
        var otherOwner = await host.SignInAsUserAsync();
        var otherBusinessId = await host.CreateDraftAsync(otherOwner.Token, "Ravi Plumbing");
        await GrantAsync(otherOwner.UserId, "OWNER", otherBusinessId, null);
        var siblingManager = await host.SignInAsUserAsync();
        var siblingId = await StorefrontOfAsync(host, ready.Owner.Token, ready.BusinessId, "Meera Tailoring East");
        await GrantAsync(siblingManager.UserId, "BRANCH_MANAGER", ready.BusinessId.ToString(), siblingId);
        var editor = await host.SignInAsUserAsync();
        await GrantAsync(editor.UserId, "CATALOG_EDITOR", ready.BusinessId.ToString(), ready.BranchId);
        return [otherOwner.Token, siblingManager.Token, editor.Token, await host.SignInAsync()];
    }

    /// <summary>The outbox payloads of one event type about one aggregate, oldest first.</summary>
    protected async Task<List<JsonElement>> PayloadsAsync(string type, Guid aggregateId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var payloads = await connection.QueryAsync<string>("""
            SELECT payload::text FROM platform.outbox_events
            WHERE type = @type AND aggregate_id = @aggregateId ORDER BY occurred_at, id
            """, new { type, aggregateId });
        return payloads.Select(payload => JsonDocument.Parse(payload).RootElement.Clone()).ToList();
    }

    /// <summary>The audit rows of one action about one target, oldest first.</summary>
    protected async Task<List<ScheduleAudit>> AuditRowsAsync(string action, Guid targetId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<ScheduleAudit>("""
            SELECT category, target_type AS targetType, business_id AS businessId, branch_id AS branchId,
                   reason_code AS reasonCode, diff::text AS diff, actor_id AS actorId
            FROM admin.audit_events WHERE action = @action AND target_id = @targetId ORDER BY occurred_at, id
            """, new { action, targetId })).ToList();
    }

    protected static async Task<JsonElement> OkAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        return await ProviderApiTestHost.JsonAsync(response);
    }

    /// <summary>A 400's field errors, as (field, code) pairs in their order.</summary>
    protected static async Task<List<(string Field, string Code)>> FieldErrorsAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await ProviderApiTestHost.JsonAsync(response);
        Assert.Equal("validation_failed", problem.GetProperty("code").GetString());
        return problem.GetProperty("errors").EnumerateArray()
            .Select(error => (error.GetProperty("field").GetString()!, error.GetProperty("code").GetString()!))
            .ToList();
    }

    protected sealed record ScheduleAudit
    {
        public required string Category { get; init; }
        public required string TargetType { get; init; }
        public Guid BusinessId { get; init; }
        public Guid? BranchId { get; init; }
        public string? ReasonCode { get; init; }
        public required string Diff { get; init; }
        public Guid? ActorId { get; init; }
    }
}
