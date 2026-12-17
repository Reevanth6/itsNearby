using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 4a: what the publication tests share (API-40.13, API-40.14; design §16.2). A ready branch is a
/// service provider's of a verified business (a claim decision's state, set directly), with a phone and an area,
/// created by one user and run by its OWNER, another. The database is shared, and other tests (the availability
/// refresh) read every public branch, so each test's businesses are hidden when it ends, and every search row their
/// branches got (slice 4b) deleted: the documents, the open-now rows and the index state, which would otherwise let a
/// rerun's equal version skip its document.
/// </summary>
public abstract class BranchPublicationTestBase(PostgresFixture database) : BranchServiceAreaTestBase(database),
    IAsyncLifetime
{
    protected const string Mobile = "+919876543210";

    private readonly List<Guid> businessesMade = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            UPDATE provider.businesses SET publication_status = 'HIDDEN' WHERE id = ANY(@ids);
            DELETE FROM search.search_documents WHERE business_id = ANY(@ids);
            DELETE FROM search.branch_availability
            WHERE branch_id IN (SELECT id FROM provider.branches WHERE business_id = ANY(@ids));
            DELETE FROM search.search_index_state
            WHERE aggregate_type = 'BRANCH'
              AND aggregate_id IN (SELECT id FROM provider.branches WHERE business_id = ANY(@ids));
            """, new { ids = businessesMade.ToArray() });
    }

    protected static object PhoneContacts(string number = Mobile) =>
        new { contacts = new[] { new { kind = "PHONE", value = number, isPrimary = true } } };

    /// <summary>
    /// A ready branch; a service provider's unless <paramref name="branchOf"/> gives another body. A branch with a
    /// service area covers 2 km; a storefront has none.
    /// </summary>
    private protected async Task<ReadyBranch> ReadyBranchAsync(ProviderApiTestHost host,
        Func<string, object>? branchOf = null)
    {
        var creator = await host.SignInAsync();
        var owner = await host.SignInAsUserAsync();
        var businessId = await host.CreateDraftAsync(creator);
        var created = await CreatedAsync(await host.PostAsync(Branches, creator,
            branchOf?.Invoke(businessId) ?? ServiceArea(businessId, Home())));
        var branchId = created.GetProperty("id").GetGuid();
        businessesMade.Add(Guid.Parse(businessId));
        await GrantAsync(owner.UserId, "OWNER", businessId, null);
        await ExecuteAsync("UPDATE provider.businesses SET verification_status = 'VERIFIED' WHERE id = @id",
            Guid.Parse(businessId));
        if (created.GetProperty("locationType").GetString() != "STOREFRONT")
            await SetAsync(host, owner.Token, await ReadAsync(host, owner.Token, branchId), Areas(Radius(2)));
        await PutOkAsync(host, owner.Token, await ReadAsync(host, owner.Token, branchId), "contacts", PhoneContacts());
        return new ReadyBranch(creator, owner, Guid.Parse(businessId), await ReadAsync(host, owner.Token, branchId));
    }

    /// <summary>A ready branch, published through API-40.13.</summary>
    private protected async Task<ReadyBranch> PublishedBranchAsync(ProviderApiTestHost host,
        Func<string, object>? branchOf = null)
    {
        var ready = await ReadyBranchAsync(host, branchOf);
        var response = await PublishAsync(host, ready.Owner.Token, ready.Branch);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return ready with { Branch = await ReadAsync(host, ready.Owner.Token, ready.BranchId) };
    }

    private protected static async Task PutOkAsync(ProviderApiTestHost host, string token, JsonElement branch,
        string set, object body) =>
        Assert.Equal(HttpStatusCode.OK, (await PutAsync(host, token, branch, set, body)).StatusCode);

    /// <summary>API-40.13 at the version the branch was read, with a fresh Idempotency-Key.</summary>
    private protected static Task<HttpResponseMessage> PublishAsync(ProviderApiTestHost host, string token,
        JsonElement branch) =>
        host.SendAsync(HttpMethod.Post, $"{Branches}/{branch.GetProperty("id").GetString()}/publish", token, null,
            new Dictionary<string, string>
            {
                ["If-Match"] = $"\"{branch.GetProperty("version").GetInt32()}\"",
                ["Idempotency-Key"] = Guid.NewGuid().ToString()
            });

    /// <summary>API-40.14 (<c>unpublish</c> or <c>archive</c>) at the version the branch was read.</summary>
    private protected static Task<HttpResponseMessage> ChangeAsync(ProviderApiTestHost host, string token,
        JsonElement branch, string action, string? reason) =>
        host.SendAsync(HttpMethod.Post, $"{Branches}/{branch.GetProperty("id").GetString()}/{action}", token,
            new { reason },
            new Dictionary<string, string> { ["If-Match"] = $"\"{branch.GetProperty("version").GetInt32()}\"" });

    protected async Task ExecuteAsync(string sql, Guid id)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, new { id });
    }

    protected async Task<T> ScalarAsync<T>(string sql, Guid id)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.ExecuteScalarAsync<T>(sql, new { id }))!;
    }

    /// <summary>The branch's <c>BranchUpdated</c> events, oldest first.</summary>
    protected async Task<List<BranchEvent>> EventsAsync(Guid branchId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var payloads = await connection.QueryAsync<string>("""
            SELECT payload::text FROM platform.outbox_events
            WHERE type = 'BranchUpdated' AND aggregate_id = @branchId ORDER BY occurred_at, id
            """, new { branchId });
        return payloads.Select(BranchEvent.Parse).ToList();
    }

    /// <summary>The branch's publication audit rows, oldest first.</summary>
    protected async Task<List<StatusAudit>> AuditsAsync(Guid branchId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<StatusAudit>("""
            SELECT action, category, target_type AS targetType, target_id AS targetId, business_id AS businessId,
                   diff::text AS diff
            FROM admin.audit_events
            WHERE branch_id = @branchId AND action IN ('BRANCH_PUBLISHED', 'BRANCH_UNPUBLISHED', 'BRANCH_ARCHIVED')
            ORDER BY occurred_at, id
            """, new { branchId })).ToList();
    }

    protected static async Task AssertErrorsAsync(HttpResponseMessage response, params string[] codes)
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = await ProviderApiTestHost.JsonAsync(response);
        Assert.Equal("invalid_state_transition", problem.GetProperty("code").GetString());
        Assert.Equal(codes, problem.GetProperty("errors").EnumerateArray()
            .Select(error => error.GetProperty("code").GetString()));
    }

    private protected sealed record ReadyBranch(string Creator, SignedInProvider Owner, Guid BusinessId,
        JsonElement Branch)
    {
        public Guid BranchId => Branch.GetProperty("id").GetGuid();
    }

    protected sealed record BranchEvent(Guid BranchId, Guid BusinessId, string[] ChangedFields, string Status,
        int SourceVersion)
    {
        public static BranchEvent Parse(string payload)
        {
            var root = JsonDocument.Parse(payload).RootElement;
            return new BranchEvent(root.GetProperty("branchId").GetGuid(), root.GetProperty("businessId").GetGuid(),
                root.GetProperty("changedFields").EnumerateArray().Select(field => field.GetString()!).ToArray(),
                root.GetProperty("status").GetString()!, root.GetProperty("sourceVersion").GetInt32());
        }
    }

    protected sealed record StatusAudit(string Action, string Category, string TargetType, Guid TargetId,
        Guid BusinessId, string Diff);
}
