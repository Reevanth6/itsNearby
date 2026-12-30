using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-085 (05 §2 T-03, §8 TC-S-01; API-04.2): a shop with one of everything that belongs to somebody, the people who
/// may not touch it, and its rows before and after they try. The requests are <see cref="ShopRequests"/>.
/// </summary>
public abstract class AccessMatrixTestBase(PostgresFixture database) : ReportTestBase(database), IAsyncLifetime
{
    /// <summary>
    /// Every table that holds something of the shop or of its owner, and the column that names whose it is. The shop
    /// has a row in each, so a table can't be compared empty with empty.
    /// </summary>
    private static readonly (string Table, string Column)[] TablesOfTheShop =
    [
        ("provider.businesses", "id"), ("provider.business_categories", "business_id"),
        ("provider.branches", "business_id"), ("provider.branch_private_addresses", "branch_id"),
        ("provider.branch_contacts", "branch_id"), ("provider.branch_hours", "branch_id"),
        ("provider.branch_special_hours", "branch_id"), ("provider.branch_live_status", "branch_id"),
        ("provider.service_areas", "branch_id"), ("catalog.offers", "branch_id"),
        ("provider.claims", "claimant_user_id"), ("provider.claim_evidence", "claim_id"),
        ("provider.claim_listing_drafts", "claim_id"), ("media.media_assets", "owner_user_id"),
        ("trust.report_cases", "business_id"), ("identity.users", "id"), ("identity.sessions", "user_id"),
        ("identity.consents", "user_id"), ("identity.deletion_requests", "user_id"),
        ("identity.role_assignments", "business_id"), ("engagement.search_history", "user_id"),
        ("platform.outbox_events", "aggregate_id"), ("admin.audit_events", "business_id")
    ];

    /// <summary>The claim is on a seeded listing (<see cref="ProfileSeed.ClosedBusiness"/>), with files.</summary>
    async Task IAsyncLifetime.InitializeAsync()
    {
        await ProfileSeed.WriteAsync(Database.DataSource);
        await EvidenceFiles.DeleteAllAsync(Database);
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DisposeAsync(); // OfferApiTestBase's: the public businesses are archived
        await ProfileSeed.DeleteAsync(Database.DataSource);
        await EvidenceFiles.DeleteAllAsync(Database);
    }

    /// <summary>
    /// One host for many people and many writes by each, so the limits on writes and on codes tried (03 §4.3, DB-01.1)
    /// are out of the way.
    /// </summary>
    private protected ProviderApiTestHost UnlimitedHost() => Host(new Dictionary<string, string?>
    {
        ["RateLimits:WritesPerUserPerMinute"] = "5000", ["Identity:Otp:VerifyRequestsPerIpPerMinute"] = "5000"
    });

    private protected async Task<Shop> ShopAsync(ProviderApiTestHost host)
    {
        var (branch, siblingId) = await ManagedPairAsync(host);
        await MakePublicAsync(branch.BusinessId, branch.BranchId);
        var token = branch.Owner.Token;
        await FillBranchAsync(host, token, branch.BranchId);
        var specialHours = await host.PostAsync($"{Branches}/{branch.BranchId}/special-hours", token,
            ShopRequests.Closed(host, daysFromNow: 3));
        var fan = await FanAsync(branch.BranchId);
        fan["publish"] = true;
        var offer = await CreatedOfferAsync(host, token, fan);
        await ReportedAsync(host, branch.BranchId);
        var claimId = IdOf(await CreatedAsync(await host.ClaimAsync(token, ProfileSeed.ClosedBusiness,
            "RECLAIM_UNMANAGED")));
        var mediaId = await EvidenceFiles.UploadAsync(host, Database, token, "application/pdf");
        var evidence = await host.PostAsync($"/v1/provider/claims/{claimId}/evidence", token,
            new { evidenceType = "TRADE_LICENSE", mediaAssetId = mediaId });
        var draft = await host.SendAsync(HttpMethod.Put, $"/v1/provider/claims/{claimId}/listing-draft", token,
            ShopRequests.ListingWords);
        Assert.Equal(HttpStatusCode.OK, draft.StatusCode);
        var phone = await ScalarAsync<string>("SELECT phone_e164 FROM identity.users WHERE id = @UserId",
            branch.Owner);
        await host.Auth.SignInAsync(phone); // a second session, for the owner to end

        return new Shop
        {
            Owner = branch.Owner, Creator = branch.Creator, OwnersPhone = phone,
            BusinessId = branch.BusinessId, BranchId = branch.BranchId, SiblingId = siblingId,
            SpecialHoursId = IdOf(await CreatedAsync(specialHours)), OfferId = IdOf(offer),
            CatalogItemId = await ScalarAsync<Guid>("SELECT catalog_item_id FROM catalog.offers WHERE id = @id",
                new { id = IdOf(offer) }),
            CaseId = await CaseOfAsync(branch.BranchId), ClaimId = claimId,
            EvidenceId = IdOf(await CreatedAsync(evidence)), MediaId = Guid.Parse(mediaId),
            SpareMediaId = Guid.Parse(await EvidenceFiles.UploadAsync(host, Database, token, "application/pdf")),
            OtherSessionId = await ScalarAsync<Guid>("""
                SELECT refresh_family_id FROM identity.sessions WHERE user_id = @UserId ORDER BY id DESC LIMIT 1
                """, branch.Owner),
            SearchId = await SearchedAsync(branch.Owner.UserId),
            DataFileId = await DataFileAsync(host, token, phone)
        };
    }

    /// <summary>The contacts, hours, area and live status an owner fills in, each through its endpoint.</summary>
    private static async Task FillBranchAsync(ProviderApiTestHost host, string token, Guid branchId)
    {
        foreach (var (set, body) in new[]
                 {
                     ("contacts", ShopRequests.Contacts), ("hours", ShopRequests.Hours),
                     ("service-areas", ShopRequests.Areas)
                 })
        {
            var filled = await PutAsync(host, token, await ReadAsync(host, token, branchId), set, body);
            Assert.True(filled.IsSuccessStatusCode, $"{set}: {await filled.Content.ReadAsStringAsync()}");
        }
        var live = await host.SendAsync(HttpMethod.Put, $"{Branches}/{branchId}/live-status", token,
            ShopRequests.Busy, new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() });
        Assert.True(live.IsSuccessStatusCode, await live.Content.ReadAsStringAsync());
    }

    private async Task<Guid> SearchedAsync(Guid userId)
    {
        var id = Guid.CreateVersion7();
        await ExecuteAsync("""
            INSERT INTO engagement.search_history (id, user_id, query_text) VALUES (@id, @userId, @words)
            """, new { id, userId, words = Shop.SearchWords });
        return id;
    }

    private static async Task<Guid> DataFileAsync(ProviderApiTestHost host, string token, string phone)
    {
        var asked = await host.SendAsync(HttpMethod.Post, "/v1/me/deletion-requests", token,
            new { kind = "DATA_EXPORT" }, new Dictionary<string, string>
            {
                ["Idempotency-Key"] = Guid.NewGuid().ToString(),
                ["X-Step-Up-Token"] = await host.Auth.GrantStepUpAsync(phone, token, "DATA_EXPORT")
            });
        Assert.Equal(HttpStatusCode.Accepted, asked.StatusCode);
        return IdOf(await ProviderApiTestHost.JsonAsync(asked));
    }

    /// <summary>
    /// Who may not touch the shop's branch (T-03): another business's owner, the staff of its sibling branch, a manager
    /// whose role was ended, whoever first added the business, and a customer.
    /// </summary>
    private protected async Task<List<Caller>> OthersAsync(ProviderApiTestHost host, Shop shop)
    {
        // No endpoint ends one person's role at a shop yet (ID-04, ST-102). This is the row as
        // StaffRolesOfOwnerlessBusiness leaves it, and IProviderRoles reads it on every request.
        var formerManager = await StaffAsync(host, shop, "BRANCH_MANAGER", shop.BranchId);
        await ExecuteAsync("""
            UPDATE identity.role_assignments SET status = 'REVOKED', revoked_at = now() WHERE user_id = @UserId
            """, formerManager);
        return
        [
            new Caller("another business's owner", (await ManagedBranchAsync(host)).Owner.Token),
            new Caller("the sibling's manager",
                (await StaffAsync(host, shop, "BRANCH_MANAGER", shop.SiblingId)).Token, WorksAtSibling: true),
            new Caller("the sibling's catalog editor",
                (await StaffAsync(host, shop, "CATALOG_EDITOR", shop.SiblingId)).Token, WorksAtSibling: true),
            new Caller("a former manager", formerManager.Token),
            new Caller("the draft's creator", shop.Creator.Token),
            new Caller("a customer", await host.SignInAsync())
        ];
    }

    private protected async Task<SignedInProvider> StaffAsync(ProviderApiTestHost host, Shop shop, string role,
        Guid branchId)
    {
        var staff = await host.SignInAsUserAsync();
        await GrantAsync(staff.UserId, role, shop.BusinessId.ToString(), branchId);
        return staff;
    }

    private protected async Task<HttpResponseMessage> SendAsync(ProviderApiTestHost host, string token,
        ShopRequest request)
    {
        var headers = new Dictionary<string, string> { ["Idempotency-Key"] = Guid.NewGuid().ToString() };
        if (request.Version is { } version)
            headers["If-Match"] = $"\"{await ScalarAsync<int>(version.Sql, new { id = version.Id })}\"";
        return await host.SendAsync(request.Method, request.Path, token, request.Body, headers);
    }

    /// <summary>Each table's rows about the shop, as text.</summary>
    private protected async Task<Dictionary<string, string>> RowsOfAsync(Shop shop)
    {
        var ids = new[]
        {
            shop.BusinessId, shop.BranchId, shop.SiblingId, shop.OfferId, shop.ClaimId, shop.Owner.UserId
        };
        var rows = new Dictionary<string, string>();
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        foreach (var (table, column) in TablesOfTheShop)
        {
            var found = (await connection.QueryAsync<string>(
                $"SELECT t::text FROM {table} t WHERE t.{column} = ANY(@ids) ORDER BY 1", new { ids })).ToList();
            Assert.True(found.Count > 0, $"{table} holds nothing of the shop.");
            rows[table] = string.Join('\n', found);
        }
        return rows;
    }

    private protected static Guid IdOf(JsonElement created) => created.GetProperty("id").GetGuid();

    /// <summary>A signed-in caller who isn't the shop's owner.</summary>
    private protected sealed record Caller(string Name, string Token, bool WorksAtSibling = false);
}

/// <summary>
/// The ids of a shop and of what its owner has. <see cref="SpareMediaId"/> is a file no claim holds yet.
/// </summary>
internal sealed record Shop
{
    public const string SearchWords = "wedding gift for my sister";

    public required SignedInProvider Owner { get; init; }
    public required SignedInProvider Creator { get; init; }
    public required string OwnersPhone { get; init; }
    public required Guid BusinessId { get; init; }
    public required Guid BranchId { get; init; }
    public required Guid SiblingId { get; init; }
    public required Guid SpecialHoursId { get; init; }
    public required Guid OfferId { get; init; }
    public required Guid CatalogItemId { get; init; }
    public required Guid CaseId { get; init; }
    public required Guid ClaimId { get; init; }
    public required Guid EvidenceId { get; init; }
    public required Guid MediaId { get; init; }
    public required Guid SpareMediaId { get; init; }
    public required Guid OtherSessionId { get; init; }
    public required Guid SearchId { get; init; }
    public required Guid DataFileId { get; init; }

    /// <summary>What no other person's answer may hold; the business itself is no secret from its staff.</summary>
    public IEnumerable<string> SecretsFrom(bool staffOfTheSibling)
    {
        IEnumerable<Guid> ids =
        [
            BranchId, SpecialHoursId, OfferId, CaseId, ClaimId, EvidenceId, MediaId, SpareMediaId, OtherSessionId,
            SearchId, DataFileId, Owner.UserId
        ];
        if (!staffOfTheSibling) ids = [.. ids, BusinessId, SiblingId];
        return ids.Select(id => id.ToString()).Append(OwnersPhone[3..]).Append(SearchWords);
    }
}
