using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-121 (DEC-107): what the tests of a business's website share. A waiting link is the owner's PATCH of a verified
/// business; staff are MODERATORs with a verified factor.
/// </summary>
public abstract class BusinessWebsiteTestBase(PostgresFixture database) : BusinessProfileTestBase(database)
{
    protected const string Websites = "/v1/admin/business-websites";
    protected const string Link = "https://meera.example.in/shop";
    protected const string OtherLink = "https://couture.example.in";
    protected const string NoteWithPhone = "Called the owner on 9876543210, who knows nothing of this page.";
    protected const string MaskedNote = "Called the owner on [phone], who knows nothing of this page.";

    protected static string WebsitePath(Guid businessId) => $"{Websites}/{businessId}";

    protected static object Approve(string? website, DateTimeOffset? requestedAt, string reasonCode = "OWN_WEBSITE",
        string? note = null) => new { decision = "APPROVE", reasonCode, note, website, requestedAt };

    protected static object Reject(string? website, DateTimeOffset? requestedAt, string reasonCode = "OTHER_BUSINESS",
        string? note = "The page belongs to another shop.") =>
        new { decision = "REJECT", reasonCode, note, website, requestedAt };

    protected static object Removal(string? website, string reasonCode = "UNSAFE_OR_ADULT",
        string? note = "The page now shows something else.") => new { reasonCode, note, website };

    /// <summary>
    /// A link waiting on a verified business: a published service provider's, or a ready, unpublished one when
    /// <paramref name="isPublished"/> is false.
    /// </summary>
    private protected async Task<WaitingWebsite> WaitingWebsiteAsync(ProviderApiTestHost host, bool isPublished = true,
        Func<string, object>? branchOf = null)
    {
        var ready = isPublished ? await PublishedBranchAsync(host, branchOf) : await ReadyBranchAsync(host, branchOf);
        return await AskAsync(host, ready, Link);
    }

    /// <summary>The owner asks for this link.</summary>
    private protected async Task<WaitingWebsite> AskAsync(ProviderApiTestHost host, ReadyBranch ready, string link)
    {
        await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId, new { website = link });
        return new WaitingWebsite(ready, link, await AskedAtAsync(ready.BusinessId));
    }

    /// <summary>A business whose <see cref="Link"/> customers see, approved by a moderator.</summary>
    private protected async Task<ReadyBranch> ApprovedWebsiteAsync(ProviderApiTestHost host, StaffMember moderator,
        bool isPublished = true)
    {
        var waiting = await WaitingWebsiteAsync(host, isPublished);
        await DecidedAsync(await DecideAsync(host, moderator.Token, waiting.BusinessId,
            Approve(Link, waiting.RequestedAt)));
        return waiting.Ready;
    }

    protected async Task<DateTimeOffset> AskedAtAsync(Guid businessId) => new(DateTime.SpecifyKind(
        (await WebsiteAsync(businessId)).AskedAt.GetValueOrDefault(), DateTimeKind.Utc));

    /// <summary>A staff decision with a fresh Idempotency-Key, or <paramref name="idempotencyKey"/>.</summary>
    private protected static Task<HttpResponseMessage> DecideAsync(ProviderApiTestHost host, string token,
        Guid businessId, object body, string? idempotencyKey = null) =>
        PostAsync(host, token, $"{WebsitePath(businessId)}/decision", body, idempotencyKey);

    /// <summary>Staff stop showing the link, with a fresh Idempotency-Key.</summary>
    private protected static Task<HttpResponseMessage> RemoveAsync(ProviderApiTestHost host, string token,
        Guid businessId, object body) => PostAsync(host, token, $"{WebsitePath(businessId)}/removal", body, null);

    private protected static Task<HttpResponseMessage> ReadWebsiteAsync(ProviderApiTestHost host, string token,
        Guid businessId) => host.SendAsync(HttpMethod.Get, WebsitePath(businessId), token);

    private static Task<HttpResponseMessage> PostAsync(ProviderApiTestHost host, string token, string path,
        object body, string? idempotencyKey) =>
        host.SendAsync(HttpMethod.Post, path, token, body,
            new Dictionary<string, string> { ["Idempotency-Key"] = idempotencyKey ?? Guid.NewGuid().ToString() });

    /// <summary>What customers get of the website: whether there is one, for a guest, and the link once signed in.
    /// </summary>
    private protected static async Task<(bool HasWebsite, string? Link)> CustomersSeeAsync(ProviderApiTestHost host,
        Guid branchId)
    {
        var path = $"/v1/branches/{branchId}";
        var guest = await ProviderApiTestHost.JsonAsync(await host.Auth.Client.GetAsync(path));
        var signedIn = await ProviderApiTestHost.JsonAsync(await host.SendAsync(HttpMethod.Get, path,
            await host.SignInAsync()));
        Assert.False(guest.TryGetProperty("website", out _));
        Assert.Equal(guest.GetProperty("hasWebsite").GetBoolean(), signedIn.GetProperty("hasWebsite").GetBoolean());
        return (guest.GetProperty("hasWebsite").GetBoolean(),
            signedIn.TryGetProperty("website", out var link) ? link.GetString() : null);
    }

    /// <summary>The business's links as stored.</summary>
    protected async Task<StoredWebsite> WebsiteAsync(Guid businessId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<StoredWebsite>("""
            SELECT website_url AS asked, approved_website_url AS approved, website_asked_at AS askedAt,
                   website_asked_by AS askedBy, previous_website_url AS previous,
                   previous_website_ended_at AS previousEndedAt, version
            FROM provider.businesses WHERE id = @businessId
            """, new { businessId });
    }

    /// <summary>The business's one <c>BusinessWebsiteDecided</c>, as "decision reasonCode".</summary>
    protected async Task<string> DecidedEventAsync(Guid businessId)
    {
        var payload = Assert.Single(await PayloadsAsync("BusinessWebsiteDecided", businessId));
        Assert.Equal(["businessId", "decision", "reasonCode"], NamesOf(payload));
        Assert.Equal(businessId, payload.GetProperty("businessId").GetGuid());
        return $"{payload.GetProperty("decision").GetString()} {payload.GetProperty("reasonCode").GetString()}";
    }

    protected static async Task<JsonElement> ProblemAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        return await ProviderApiTestHost.JsonAsync(response);
    }

    private protected sealed record WaitingWebsite(ReadyBranch Ready, string Website, DateTimeOffset RequestedAt)
    {
        public Guid BusinessId => Ready.BusinessId;
    }

    protected sealed record StoredWebsite(string? Asked, string? Approved, DateTime? AskedAt, Guid? AskedBy,
        string? Previous, DateTime? PreviousEndedAt, int Version);
}
