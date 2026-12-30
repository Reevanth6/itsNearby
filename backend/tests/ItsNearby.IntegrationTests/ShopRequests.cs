using System.Text.RegularExpressions;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// One signed-in request as the shop's owner sends it, by the route it goes to (as
/// <see cref="ApiEndpoints.Describe"/> writes it).
/// </summary>
internal sealed record ShopRequest(HttpMethod Method, string Route, string Path, object? Body)
{
    /// <summary>Where the version it is sent at (If-Match) is read; null sends none.</summary>
    public (string Sql, Guid Id)? Version { get; init; }

    /// <summary>
    /// It names nobody's thing, or lists what is the caller's own: it answers anyone, and says nothing of the shop.
    /// </summary>
    public bool IsTheCallersOwn { get; init; }

    /// <summary>
    /// Anyone who works at the business may read it (API-40.4, API-40.6b); it says nothing of a branch they don't
    /// work at.
    /// </summary>
    public bool IsReadByItsStaff { get; init; }

    public string Endpoint => $"{Method} {Route}";
}

/// <summary>
/// ST-085 (T-03): every signed-in request but the staff's, with the ids of one shop. What a new endpoint must be added
/// to: <see cref="AccessMatrixTests"/> compares the list with the host's own.
/// </summary>
internal sealed partial class ShopRequests(ProviderApiTestHost host, Shop shop, object newOffer)
{
    private const string Provider = "/v1/provider";
    private const string Branch = Provider + "/branches/{branchId:guid}";
    private const string Business = Provider + "/businesses/{businessId:guid}";
    private const string Offer = Provider + "/offers/{offerId:guid}";
    private const string Claim = Provider + "/claims/{claimId:guid}";
    private const string BusinessVersion = "SELECT version FROM provider.businesses WHERE id = @id";
    private const string BranchVersion = "SELECT version FROM provider.branches WHERE id = @id";
    private const string OfferVersion = "SELECT version FROM catalog.offers WHERE id = @id";
    private const string CaseVersion = "SELECT version FROM trust.report_cases WHERE id = @id";
    private const string DraftVersion = "SELECT version FROM provider.claim_listing_drafts WHERE claim_id = @id";

    /// <summary>
    /// Not in <see cref="All"/>, each with the test that has it: they act on the session or the challenge sent with
    /// them, or on what every guest sees.
    /// </summary>
    public static readonly string[] TestedElsewhere =
    [
        "POST /v1/auth/logout", // the session of the token itself: AuthSessionTests
        "POST /v1/auth/step-up", // AuthStepUpTests: another person's challenge is refused
        "POST /v1/events/contact-click" // a tap on a public shop, stored without the person: ContactClickApiTests
    ];

    public static readonly object Contacts =
        new { contacts = new[] { new { kind = "PHONE", value = "+919845012340", isPrimary = true } } };

    public static readonly object Hours = new
    {
        regular = new[] { new { scheduleKind = "SERVICE", dayOfWeek = 1, opensAt = "09:00", closesAt = "18:00" } }
    };

    public static readonly object Areas = new { areas = new[] { new { kind = "RADIUS", radiusKm = 3 } } };
    public static readonly object Busy = new { status = "BUSY", durationHours = 1 };

    public static readonly object ListingWords =
        new { displayName = "Closed Plumbing and Sons", description = "Taps, pipes and geysers." };

    /// <summary>A day off, by the host's clock in India (03 §2).</summary>
    public static object Closed(ProviderApiTestHost host, int daysFromNow)
    {
        var day = DateOnly.FromDateTime(host.Auth.Clock.UtcNow.UtcDateTime.AddHours(5.5)).AddDays(daysFromNow)
            .ToString("yyyy-MM-dd");
        return new { dateFrom = day, dateTo = day, kind = "CLOSED" };
    }

    /// <summary>In an order in which the owner can send them all: what ends something comes last.</summary>
    public List<ShopRequest> All() =>
        [.. Reads(), .. BranchWrites(), .. OfferWrites(), .. ClaimWrites(), .. AccountWrites(), .. Endings()];

    private ShopRequest[] Reads() =>
    [
        Get(Business) with { IsReadByItsStaff = true }, Get($"{Business}/branches") with { IsReadByItsStaff = true },
        Get(Branch), Get($"{Branch}/offers"), Get($"{Branch}/public-preview"), Get($"{Branch}/schedule"),
        Get(Offer), Get(Claim), Get("/v1/media/{mediaId:guid}"),
        Get("/v1/me/data-exports/{id:guid}", shop.DataFileId),
        Own(Get($"{Provider}/reports/", query: $"?businessId={shop.BusinessId}")),
        Own(Get($"{Provider}/businesses")), Own(Get($"{Provider}/claims")),
        Own(Get($"{Provider}/live-status-options")), Own(Get("/v1/me/")), Own(Get("/v1/me/account-closure")),
        Own(Get("/v1/me/consents")), Own(Get("/v1/me/deletion-requests")), Own(Get("/v1/me/sessions")),
        Own(Get("/v1/me/search-history/")), Own(Get("/v1/me/search-history/settings"))
    ];

    private ShopRequest[] BranchWrites() =>
    [
        Request(HttpMethod.Patch, Business, new { description = "Taps and pipes since 1998." }) with
        {
            Version = (BusinessVersion, shop.BusinessId)
        },
        Request(HttpMethod.Post, $"{Provider}/branches/", new
        {
            businessId = shop.BusinessId, name = "Ravi Plumbing East", locationType = "SERVICE_AREA_ONLY",
            privateAddress = new { line1 = "9, 5th Cross", pincode = "560034" }, localityId = ProfileSeed.Koramangala
        }),
        OfBranch(HttpMethod.Patch, Branch, new { name = "Ravi Plumbing and Sons" }),
        OfBranch(HttpMethod.Put, $"{Branch}/contacts", Contacts),
        OfBranch(HttpMethod.Put, $"{Branch}/hours", Hours),
        OfBranch(HttpMethod.Put, $"{Branch}/service-areas", Areas),
        Request(HttpMethod.Post, $"{Branch}/special-hours", Closed(host, daysFromNow: 5)),
        Request(HttpMethod.Put, $"{Branch}/live-status", Busy),
        Request(HttpMethod.Post, $"{Provider}/reports/{{id:guid}}/response", new { answer = "RIGHT" },
            shop.CaseId) with { Version = (CaseVersion, shop.CaseId) }
    ];

    private ShopRequest[] OfferWrites() =>
    [
        Request(HttpMethod.Post, $"{Provider}/offers", newOffer),
        Request(HttpMethod.Post, $"{Provider}/offers/copy",
            new { fromBranchId = shop.BranchId, toBranchId = shop.SiblingId, offerIds = new[] { shop.OfferId } }),
        OfOffer(HttpMethod.Patch, Offer, new { sku = "FAN-1" }),
        Request(HttpMethod.Post, $"{Offer}/confirm", new { fields = new[] { "PRICE" } }),
        OfOffer(HttpMethod.Post, $"{Offer}/pause"), OfOffer(HttpMethod.Post, $"{Offer}/publish")
    ];

    private ShopRequest[] ClaimWrites() =>
    [
        Request(HttpMethod.Post, $"{Claim}/evidence",
            new { evidenceType = "UTILITY_BILL", mediaAssetId = shop.SpareMediaId }),
        Request(HttpMethod.Put, $"{Claim}/listing-draft", ListingWords) with
        {
            Version = (DraftVersion, shop.ClaimId)
        },
        Request(HttpMethod.Post, $"{Claim}/submit"),
        Request(HttpMethod.Post, $"{Claim}/respond", new { note = "The licence is attached." }),
        Request(HttpMethod.Post, $"{Claim}/appeals",
            new { reason = "My shop has traded here since 2019; the licence shows it." }),
        Request(HttpMethod.Post, "/v1/media/{mediaId:guid}/complete",
            new { sha256 = new string('a', 64), requestAi = false })
    ];

    private static ShopRequest[] AccountWritesOfTheCaller =>
    [
        new(HttpMethod.Patch, "/v1/me/", "/v1/me", new { displayName = "Asha" }),
        new(HttpMethod.Put, "/v1/me/consents", "/v1/me/consents",
            new { consents = new[] { new { type = "TERMS", granted = true, policyVersion = "draft-2026-11" } } }),
        new(HttpMethod.Put, "/v1/me/search-history/settings", "/v1/me/search-history/settings",
            new { isRecordingEnabled = true }),
        new(HttpMethod.Post, "/v1/me/deletion-requests", "/v1/me/deletion-requests", new { kind = "DATA_EXPORT" }),
        new(HttpMethod.Post, $"{Provider}/businesses", $"{Provider}/businesses", new
        {
            displayName = "Kaveri Tailors", primaryCategoryId = ProfileSeed.Plumbing, acknowledgeDuplicates = true
        }),
        new(HttpMethod.Post, $"{Provider}/businesses/duplicate-check", $"{Provider}/businesses/duplicate-check",
            new { name = "Kaveri Tailors" }),
        new(HttpMethod.Post, $"{Provider}/geo/geocode-address", $"{Provider}/geo/geocode-address",
            new { line1 = "9, 5th Cross", localityId = ProfileSeed.Koramangala, pincode = "560034" })
    ];

    private ShopRequest[] AccountWrites() =>
    [
        .. AccountWritesOfTheCaller.Select(Own),
        // A claim on a business that somebody runs opens nothing (D016, T-04).
        Own(Request(HttpMethod.Post, $"{Provider}/claims",
            new { claimType = "CLAIM_EXISTING", businessId = shop.BusinessId, relationship = "OWNER" })),
        // The file is the caller's, whatever business it names (developer notes, "Small rules…").
        Own(Request(HttpMethod.Post, "/v1/media/uploads", new
        {
            purpose = "CLAIM_EVIDENCE", businessId = shop.BusinessId, mimeType = "application/pdf", sizeBytes = 24,
            rightsAttestation = true
        }))
    ];

    private ShopRequest[] Endings() =>
    [
        Request(HttpMethod.Delete, "/v1/me/search-history/{id:guid}", id: shop.SearchId),
        Own(Request(HttpMethod.Delete, "/v1/me/search-history/")),
        Request(HttpMethod.Delete, "/v1/me/sessions/{id:guid}", id: shop.OtherSessionId),
        Request(HttpMethod.Delete, $"{Claim}/listing-draft"),
        Request(HttpMethod.Delete, $"{Claim}/evidence/{{evidenceId:guid}}"),
        Request(HttpMethod.Post, $"{Claim}/withdraw"),
        Request(HttpMethod.Delete, $"{Branch}/live-status"),
        Request(HttpMethod.Delete, $"{Branch}/special-hours/{{specialHoursId:guid}}"),
        OfOffer(HttpMethod.Delete, Offer),
        OfBranch(HttpMethod.Post, $"{Branch}/unpublish", new { reason = "OTHER" }),
        OfBranch(HttpMethod.Post, $"{Branch}/publish"),
        Request(HttpMethod.Post, $"{Business}/operational-status",
            new { status = "TEMPORARILY_CLOSED", reasonCode = "HOLIDAY" }) with
        {
            Version = (BusinessVersion, shop.BusinessId)
        },
        OfBranch(HttpMethod.Post, $"{Branch}/archive", new { reason = "OTHER" })
    ];

    private static ShopRequest Own(ShopRequest request) => request with { IsTheCallersOwn = true };

    private ShopRequest Get(string route, Guid id = default, string query = "")
    {
        var request = Request(HttpMethod.Get, route, id: id);
        return request with { Path = request.Path + query };
    }

    private ShopRequest OfBranch(HttpMethod method, string route, object? body = null) =>
        Request(method, route, body) with { Version = (BranchVersion, shop.BranchId) };

    private ShopRequest OfOffer(HttpMethod method, string route, object? body = null) =>
        Request(method, route, body) with { Version = (OfferVersion, shop.OfferId) };

    /// <summary>A request to the route with the shop's ids; <c>id</c> is what a plain <c>{id:guid}</c> names.</summary>
    private ShopRequest Request(HttpMethod method, string route, object? body = null, Guid id = default) =>
        new(method, route, RouteParameter().Replace(route, match => IdNamed(match.Groups[1].Value, id).ToString())
            .TrimEnd('/'), body);

    private Guid IdNamed(string parameter, Guid id) => parameter switch
    {
        "businessId" => shop.BusinessId,
        "branchId" => shop.BranchId,
        "offerId" => shop.OfferId,
        "claimId" => shop.ClaimId,
        "evidenceId" => shop.EvidenceId,
        "mediaId" => shop.MediaId,
        "specialHoursId" => shop.SpecialHoursId,
        "id" when id != default => id,
        _ => throw new ArgumentException($"The shop has nothing for {{{parameter}}}.", nameof(parameter))
    };

    [GeneratedRegex(@"\{(\w+)(?::\w+)?\}")]
    private static partial Regex RouteParameter();
}
