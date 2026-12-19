using System.Net;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice b0b: what the staff rename tests share (design §21.3, §22.3, §24; DEC-055, DEC-056). A waiting rename
/// is the owner's PATCH of a verified business's two names; staff are MODERATORs with a verified factor.
/// </summary>
public abstract class BusinessRenameTestBase(PostgresFixture database) : BusinessProfileTestBase(database)
{
    protected const string Renames = "/v1/admin/business-renames";
    protected const string NewName = "Meera Couture";
    protected const string NewNameKn = "ಮೀರಾ ಕುಟೂರ್";
    protected const string NoteWithPhone = "Called the owner on 9876543210, who could not explain the name.";
    protected const string MaskedNote = "Called the owner on [phone], who could not explain the name.";

    protected static string RenamePath(Guid businessId) => $"{Renames}/{businessId}";

    protected static object Approve(DateTimeOffset? requestedAt, string reasonCode = "MATCHES_BUSINESS",
        string? note = null) => new { decision = "APPROVE", reasonCode, note, requestedAt };

    protected static object Reject(DateTimeOffset? requestedAt, string reasonCode = "MISLEADING",
        string note = "The new name is another shop's name.") =>
        new { decision = "REJECT", reasonCode, note, requestedAt };

    /// <summary>
    /// A rename waiting on a verified business: a published service provider's unless <paramref name="branchOf"/>
    /// gives another branch, or a ready, unpublished one when <paramref name="isPublished"/> is false.
    /// </summary>
    private protected async Task<WaitingRename> WaitingRenameAsync(ProviderApiTestHost host, bool isPublished = true,
        Func<string, object>? branchOf = null)
    {
        var ready = isPublished ? await PublishedBranchAsync(host, branchOf) : await ReadyBranchAsync(host, branchOf);
        var renamed = await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId,
            new { displayName = NewName, displayNameKn = NewNameKn });
        return new WaitingRename(ready, renamed.GetProperty("displayName").GetString()!,
            renamed.GetProperty("pendingName").GetProperty("requestedAt").GetDateTimeOffset());
    }

    /// <summary>A staff decision with a fresh Idempotency-Key, or <paramref name="idempotencyKey"/>.</summary>
    private protected static Task<HttpResponseMessage> DecideAsync(ProviderApiTestHost host, string token,
        Guid businessId, object body, string? idempotencyKey = null) =>
        host.SendAsync(HttpMethod.Post, $"{RenamePath(businessId)}/decision", token, body,
            new Dictionary<string, string> { ["Idempotency-Key"] = idempotencyKey ?? Guid.NewGuid().ToString() });

    private protected static async Task<HttpResponseMessage> ReadRenameAsync(ProviderApiTestHost host, string token,
        Guid businessId) => await host.SendAsync(HttpMethod.Get, RenamePath(businessId), token);

    /// <summary>The business's names as stored: public, waiting and previous.</summary>
    protected async Task<StoredNames> NamesAsync(Guid businessId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<StoredNames>("""
            SELECT display_name AS displayName, display_name_kn AS displayNameKn,
                   pending_display_name AS pendingDisplayName, pending_display_name_kn AS pendingDisplayNameKn,
                   name_review_since AS nameReviewSince, name_review_requested_by AS requestedBy,
                   previous_display_name AS previousDisplayName, previous_display_name_kn AS previousDisplayNameKn,
                   previous_name_replaced_at AS previousNameReplacedAt, version
            FROM provider.businesses WHERE id = @businessId
            """, new { businessId });
    }

    /// <summary>The business's audit rows of one action, oldest first, with the actor's role and the note.</summary>
    protected async Task<List<RenameAuditRow>> RenameAuditsAsync(Guid businessId, string action)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<RenameAuditRow>("""
            SELECT category, target_type AS targetType, business_id AS businessId, actor_id AS actorId,
                   actor_role AS actorRole, reason_code AS reasonCode, reason_text AS reasonText, diff::text AS diff
            FROM admin.audit_events WHERE target_id = @businessId AND action = @action
            ORDER BY occurred_at, id
            """, new { businessId, action })).ToList();
    }

    /// <summary>The business's <c>BusinessRenameDecided</c> payloads, oldest first, as JSON text.</summary>
    protected async Task<List<string>> DecidedEventsAsync(Guid businessId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<string>("""
            SELECT payload::text FROM platform.outbox_events
            WHERE type = 'BusinessRenameDecided' AND aggregate_id = @businessId ORDER BY occurred_at, id
            """, new { businessId })).ToList();
    }

    protected static async Task<RenameDecisionAnswer> DecidedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var answer = await ProviderApiTestHost.JsonAsync(response);
        return new RenameDecisionAnswer(answer.GetProperty("businessId").GetGuid(),
            answer.GetProperty("version").GetInt32());
    }

    private protected sealed record WaitingRename(ReadyBranch Ready, string PublicName, DateTimeOffset RequestedAt)
    {
        public Guid BusinessId => Ready.BusinessId;
    }

    protected sealed record RenameDecisionAnswer(Guid BusinessId, int Version);

    protected sealed record StoredNames
    {
        public required string DisplayName { get; init; }
        public string? DisplayNameKn { get; init; }
        public string? PendingDisplayName { get; init; }
        public string? PendingDisplayNameKn { get; init; }
        public DateTime? NameReviewSince { get; init; }
        public Guid? RequestedBy { get; init; }
        public string? PreviousDisplayName { get; init; }
        public string? PreviousDisplayNameKn { get; init; }
        public DateTime? PreviousNameReplacedAt { get; init; }
        public int Version { get; init; }

        /// <summary>No rename waits: the four columns are clear.</summary>
        public bool IsClear => PendingDisplayName is null && PendingDisplayNameKn is null && NameReviewSince is null
                               && RequestedBy is null;
    }

    protected sealed record RenameAuditRow(string Category, string TargetType, Guid BusinessId, Guid ActorId,
        string? ActorRole, string? ReasonCode, string? ReasonText, string Diff);
}
