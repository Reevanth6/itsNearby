using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-051 slice 5: what the staff-check tests share (design §26–§31). A shop is published at the shop in
/// Koramangala, then moved 2 km north to an address in Jayanagar (pincode 560041), which waits for staff as
/// MOVED_FAR; the geocoder agrees with each GPS point, so no other reason applies. Staff are MODERATORs with a
/// verified factor.
/// </summary>
public abstract class BranchReviewTestBase(PostgresFixture database) : BranchPublicationTestBase(database)
{
    protected const string Locations = "/v1/admin/branch-locations";
    protected const string Contacts = "/v1/admin/branch-contacts";
    protected const string MovedPincode = "560041";
    protected const string NoteWithPhone = "Called the owner on 9876543210, who confirmed the move.";
    protected const string MaskedNote = "Called the owner on [phone], who confirmed the move.";

    protected static object Clear(string reasonCode = "LOCATION_CONFIRMED", string? note = null) =>
        new { decision = "CLEAR", reasonCode, note };

    protected static object Reject(string reasonCode = "LOCATION_NOT_CONFIRMED",
        string note = "The owner could not confirm the new shop.") => new { decision = "REJECT", reasonCode, note };

    protected static readonly object PhonesChecked = new { decision = "CLEAR", reasonCode = "PHONES_CONFIRMED" };

    /// <summary>A shop published at <see cref="BranchApiTestBase.AtTheShop"/>.</summary>
    private protected async Task<ReadyBranch> PublishedShopAsync(ProviderApiTestHost host, bool isHybrid = false)
    {
        Geocoder.Answer = AtTheShop;
        return await PublishedBranchAsync(host, businessId => isHybrid
            ? Hybrid(businessId, Gps(AtTheShop))
            : Storefront(businessId, Gps(AtTheShop)));
    }

    /// <summary>The owner's patch moving the shop 2 km north, into Jayanagar.</summary>
    private protected async Task<HttpResponseMessage> MoveFarAsync(ProviderApiTestHost host, ReadyBranch shop)
    {
        Geocoder.Answer = TwoKilometresNorth;
        var current = await ReadAsync(host, shop.Owner.Token, shop.BranchId);
        return await PatchAsync(host, shop.Owner.Token, current, new
        {
            publicLocation = Gps(TwoKilometresNorth, addressText: "1, 100 Feet Road"),
            localityId = Jayanagar,
            pincode = MovedPincode
        });
    }

    /// <summary>A published shop whose move waits for staff; its branch read after the move.</summary>
    private protected async Task<ReadyBranch> WaitingShopAsync(ProviderApiTestHost host, bool isHybrid = false)
    {
        var shop = await PublishedShopAsync(host, isHybrid);
        var moved = await MoveFarAsync(host, shop);
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        return shop with { Branch = await ProviderApiTestHost.JsonAsync(moved) };
    }

    /// <summary>A draft shop whose GPS point is far from its address, flagged in place (GPS_FAR_FROM_ADDRESS).
    /// </summary>
    private protected async Task<(SignedInProvider Owner, JsonElement Branch)> FlaggedDraftAsync(
        ProviderApiTestHost host)
    {
        var owner = await host.SignInAsUserAsync();
        var businessId = await host.CreateDraftAsync(owner.Token);
        Geocoder.Answer = AtTheShop;
        var branch = await CreatedAsync(await host.PostAsync(Branches, owner.Token,
            Storefront(businessId, Gps(TwoKilometresNorth))));
        Assert.Equal("GPS_FAR_FROM_ADDRESS", ReviewReasonOf(branch));
        return (owner, branch);
    }

    /// <summary>
    /// A phone flag set as the 4th change in 30 days leaves it (DEC-050), with a change row by the owner.
    /// </summary>
    private protected async Task FlagPhonesAsync(Guid branchId, Guid authorId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO provider.branch_contact_changes (id, branch_id, previous_phones, actor_user_id)
            VALUES (@id, @branchId, ARRAY['+919876543299'], @authorId);
            UPDATE provider.branches
            SET contact_review_reason = 'PHONE_CHANGE_LIMIT', contact_review_since = now()
            WHERE id = @branchId;
            """, new { id = Guid.CreateVersion7(), branchId, authorId });
    }

    /// <summary>A staff decision with a fresh Idempotency-Key and the branch's current version.</summary>
    private protected async Task<HttpResponseMessage> DecideAsync(ProviderApiTestHost host, string token,
        string list, Guid branchId, object body, int? version = null)
    {
        var headers = new Dictionary<string, string>
        {
            ["Idempotency-Key"] = Guid.NewGuid().ToString(),
            ["If-Match"] = $"\"{version ?? await VersionAsync(branchId)}\""
        };
        return await host.SendAsync(HttpMethod.Post, $"{list}/{branchId}/decision", token, body, headers);
    }

    protected async Task<int> VersionAsync(Guid branchId) =>
        await ScalarAsync<int>("SELECT version FROM provider.branches WHERE id = @id", branchId);

    /// <summary>Every item of a staff list, page by page, with each page's size.</summary>
    private protected static async Task<(List<JsonElement> Items, List<int> PageSizes)> AllItemsAsync(
        ProviderApiTestHost host, string token, string list)
    {
        var items = new List<JsonElement>();
        var sizes = new List<int>();
        string? cursor = null;
        do
        {
            var path = cursor is null ? list : $"{list}?cursor={Uri.EscapeDataString(cursor)}";
            var response = await host.SendAsync(HttpMethod.Get, path, token);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var page = await ProviderApiTestHost.JsonAsync(response);
            var pageItems = page.GetProperty("items").EnumerateArray().ToList();
            items.AddRange(pageItems);
            sizes.Add(pageItems.Count);
            cursor = page.GetProperty("nextCursor").GetString();
        } while (cursor is not null);
        return (items, sizes);
    }

    protected static JsonElement ItemOf(IEnumerable<JsonElement> items, Guid branchId) =>
        Assert.Single(items, item => item.GetProperty("branchId").GetGuid() == branchId);

    /// <summary>The branch's review columns as stored.</summary>
    protected async Task<StoredFlags> FlagsAsync(Guid branchId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<StoredFlags>("""
            SELECT status, location_review_reason AS locationReason, location_review_since AS locationSince,
                   contact_review_reason AS contactReason, contact_review_since AS contactSince,
                   ST_Y(public_point::geometry) AS publicLat, ST_X(public_point::geometry) AS publicLon,
                   public_address_text AS publicAddressText, locality_id::text AS localityId, pincode,
                   location_source AS locationSource, location_confirmed_at AS confirmedAt,
                   pending_public_point IS NOT NULL AS hasPendingPoint,
                   pending_public_address_text AS pendingAddressText, pending_locality_id::text AS pendingLocalityId,
                   pending_pincode AS pendingPincode, pending_location_source AS pendingSource,
                   pending_location_accuracy_m AS pendingAccuracyM, version
            FROM provider.branches WHERE id = @branchId
            """, new { branchId });
    }

    /// <summary>The branch's outbox events of one type, oldest first, as JSON text.</summary>
    protected async Task<List<string>> PayloadsAsync(Guid branchId, string type)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<string>("""
            SELECT payload::text FROM platform.outbox_events
            WHERE type = @type AND aggregate_id = @branchId ORDER BY occurred_at, id
            """, new { branchId, type })).ToList();
    }

    /// <summary>The branch's audit rows of one action, oldest first.</summary>
    protected async Task<List<DecisionAuditRow>> DecisionAuditsAsync(Guid branchId, string action)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return (await connection.QueryAsync<DecisionAuditRow>("""
            SELECT category, target_type AS targetType, target_id AS targetId, business_id AS businessId,
                   actor_id AS actorId, actor_role AS actorRole, reason_code AS reasonCode,
                   reason_text AS reasonText, diff::text AS diff
            FROM admin.audit_events WHERE branch_id = @branchId AND action = @action
            ORDER BY occurred_at, id
            """, new { branchId, action })).ToList();
    }

    protected sealed record StoredFlags
    {
        public required string Status { get; init; }
        public string? LocationReason { get; init; }
        public DateTime? LocationSince { get; init; }
        public string? ContactReason { get; init; }
        public DateTime? ContactSince { get; init; }
        public double? PublicLat { get; init; }
        public double? PublicLon { get; init; }
        public string? PublicAddressText { get; init; }
        public string? LocalityId { get; init; }
        public string? Pincode { get; init; }
        public string? LocationSource { get; init; }
        public DateTime? ConfirmedAt { get; init; }
        public bool HasPendingPoint { get; init; }
        public string? PendingAddressText { get; init; }
        public string? PendingLocalityId { get; init; }
        public string? PendingPincode { get; init; }
        public string? PendingSource { get; init; }
        public int? PendingAccuracyM { get; init; }
        public int Version { get; init; }

        public (double?, double?) PublicPoint => (PublicLat, PublicLon);

        /// <summary>Nothing waits and no location flag is up.</summary>
        public bool IsLocationClear => LocationReason is null && LocationSince is null && !HasPendingPoint
                                       && PendingAddressText is null && PendingLocalityId is null
                                       && PendingPincode is null && PendingSource is null && PendingAccuracyM is null;
    }

    protected sealed record DecisionAuditRow(string Category, string TargetType, Guid TargetId, Guid BusinessId,
        Guid ActorId, string? ActorRole, string? ReasonCode, string? ReasonText, string Diff);
}
