using System.Text.RegularExpressions;

namespace ItsNearby.Modules.Analytics;

/// <summary>
/// A fault in the web, as a browser sends it (ST-088 design §3, DEC-080). Every field is checked by
/// <see cref="ClientErrorRules"/>; anything the rules don't know is refused or becomes <c>unknown</c>.
/// </summary>
public sealed record ClientErrorRequest(string? Kind, string? Name, string? Route, string? Release)
{
    /// <summary>The number of a minified React error, which says nothing without it.</summary>
    public int? ReactCode { get; init; }
    public string? Problem { get; init; }
    public string? Symbol { get; init; }
    public string? Code { get; init; }
    public IReadOnlyList<ClientErrorFrame?>? Frames { get; init; }
    public IReadOnlyList<ClientErrorStep?>? Steps { get; init; }
    public string? CorrelationId { get; init; }
    public string? Screen { get; init; }
    public string? Locale { get; init; }
    public bool? IsOnline { get; init; }
    public bool? IsSignedIn { get; init; }
}

/// <summary>A place in one of our own scripts.</summary>
public sealed record ClientErrorFrame(string? File, int Line, int Column);

/// <summary>
/// What happened before: a <c>page</c> opened, or a <c>call</c> to our API with the status it answered (0: no answer).
/// </summary>
public sealed record ClientErrorStep(string? Kind, string? What, int? Status, int SecondsBefore);

/// <summary>
/// What a report may hold: values from lists, numbers in range and names from our own code, so that neither a person's
/// words nor a stranger's text reach the logs (ST-088 design §3; security review S-3). Reports are unauthenticated:
/// the rules bound what a forged one says, not that it is true.
/// </summary>
public static partial class ClientErrorRules
{
    public const string Unknown = "unknown";
    public const string Other = "other";
    public const int MaximumFrames = 10;
    public const int MaximumSteps = 10;
    private const int MaximumPosition = 10_000_000;
    private const int MaximumSecondsBefore = 86_400;
    private const int MaximumReactCode = 9_999;
    private const int MaximumDigits = 4;
    private const int MaximumFileDigits = 8;
    private const int FileEndLength = 20; // the hash and ".js", with the character before them
    private const string AppFolder = "chunks/app/";

    public static readonly IReadOnlySet<string> Kinds = Set("render", "script", "promise", "unreadable-answer");

    public static readonly IReadOnlySet<string> Names = Set("Error", "TypeError", "ReferenceError", "RangeError",
        "SyntaxError", "URIError", "EvalError", "AggregateError", "DOMException", "ChunkLoadError", "ApiError", Other);

    /// <summary>What the browser recognised in the engine's message; the message itself is never sent.</summary>
    public static readonly IReadOnlySet<string> Problems = Set("read-of-undefined", "set-of-undefined",
        "not-a-function", "not-defined", "not-iterable", "load-failed", "chunk-failed", "too-deep", "hydration", Other);

    /// <summary>
    /// Which of our answers the web couldn't read. A code it has and we don't yet becomes <see cref="Other"/>.
    /// </summary>
    public static readonly IReadOnlySet<string> Codes = Set("search", "suggestions", "profile", "offers", "taxonomy",
        "location", "sign-in", "provider", "claims", "admin", "grievance", Other);

    private static readonly IReadOnlySet<string> Screens = Set("small", "medium", "large");
    private static readonly IReadOnlySet<string> Locales = Set("en", "kn");
    private static readonly IReadOnlySet<string> StepKinds = Set("page", "call");

    /// <summary>
    /// The web's pages (<c>web/src/app/**/page.tsx</c>, without its route groups and its catch-all for addresses no
    /// page has). The web's tests compare its folder, its own list and this one (<c>contract.test.ts</c>), so a new
    /// page is added here; until then its faults say <c>unknown</c>.
    /// </summary>
    public static readonly IReadOnlySet<string> Pages = Set(
        "/admin", "/admin/authenticator", "/admin/branches", "/admin/branches/contacts/[branchId]",
        "/admin/branches/locations/[branchId]", "/admin/business-renames", "/admin/business-renames/[businessId]",
        "/admin/business-websites", "/admin/business-websites/[businessId]",
        "/admin/businesses", "/admin/businesses/[businessId]", "/admin/users", "/admin/users/[userId]",
        "/admin/grievances", "/admin/grievances/[grievanceId]", "/admin/reports", "/admin/reports/[caseId]",
        "/admin/verification", "/admin/verification/[caseId]",
        "/admin/zero-results", "/provider", "/provider/b/[businessId]", "/provider/b/[businessId]/branches",
        "/provider/b/[businessId]/branches/[branchId]", "/provider/b/[businessId]/branches/[branchId]/catalog",
        "/provider/b/[businessId]/branches/[branchId]/catalog/[offerId]",
        "/provider/b/[businessId]/branches/[branchId]/catalog/new",
        "/provider/b/[businessId]/branches/[branchId]/hours",
        "/provider/b/[businessId]/branches/[branchId]/standee",
        "/provider/b/[businessId]/branches/[branchId]/status",
        "/provider/b/[businessId]/branches/new", "/provider/b/[businessId]/profile", "/provider/claims/[claimId]",
        "/provider/onboarding", "/[locale]", "/[locale]/account", "/[locale]/account/deleted",
        "/[locale]/b/[branchPath]", "/[locale]/b/[branchPath]/o/[offerPath]",
        "/[locale]/b/[branchPath]/o/[offerPath]/report", "/[locale]/b/[branchPath]/report",
        "/[locale]/b/[branchPath]/offers", "/[locale]/c/[categorySlug]", "/[locale]/c/[categorySlug]/[localitySlug]",
        "/[locale]/categories", "/[locale]/for-business", "/[locale]/grievance",
        "/[locale]/legal/about", "/[locale]/legal/grievance-officer", "/[locale]/legal/how-results-are-ordered",
        "/[locale]/legal/privacy", "/[locale]/legal/terms", "/[locale]/legal/verified-business",
        "/[locale]/search", "/[locale]/signin");

    /// <summary>The field that breaks a rule, or null. Only its name is ever logged, never what it held.</summary>
    public static string? ProblemOf(ClientErrorRequest report)
    {
        if (report.Kind is null || !Kinds.Contains(report.Kind)) return "kind";
        if (report.Name is null || !Names.Contains(report.Name)) return "name";
        if (report.Release is null || !ReleaseShape().IsMatch(report.Release)) return "release";
        if (report.ReactCode is < 1 or > MaximumReactCode) return "reactCode";
        if (report.Problem is { } problem && !Problems.Contains(problem)) return "problem";
        if (report.Symbol is { } symbol && !IsSymbol(symbol)) return "symbol";
        if (report.CorrelationId is { } id && !IsId(id)) return "correlationId";
        if (report.Screen is { } screen && !Screens.Contains(screen)) return "screen";
        if (report.Locale is { } locale && !Locales.Contains(locale)) return "locale";
        if (report.Frames is { } frames && (frames.Count > MaximumFrames || !frames.All(IsFrame))) return "frames";
        return AreSteps(report.Steps) ? null : "steps";
    }

    /// <summary>The page if we know it, else <see cref="Unknown"/>: the web may be newer than this API.</summary>
    public static string PageOf(string? route) => route is not null && Pages.Contains(route) ? route : Unknown;

    /// <summary>The code if we know it, <see cref="Other"/> if not, null when there is none.</summary>
    public static string? CodeOf(string? code) => code is null || Codes.Contains(code) ? code : Other;

    /// <summary>
    /// The script, with its folders only when they are those of a page we know: a folder's name is the sender's text.
    /// </summary>
    public static string FileOf(string file)
    {
        if (!file.StartsWith(AppFolder, StringComparison.Ordinal)) return file;
        var end = file.LastIndexOf('/');
        var folders = file[..end].Split('/').Skip(2).Where(folder => !folder.StartsWith('('));
        var path = string.Concat(folders.Select(folder => "/" + folder)) + "/";
        var isKnown = path == "/" || Pages.Any(page => $"{page}/".StartsWith(path, StringComparison.Ordinal));
        return isKnown ? file : AppFolder + Unknown + file[end..];
    }

    /// <summary>Whose page it is: a label, so only these four.</summary>
    public static string SurfaceOf(string page) => page switch
    {
        Unknown => Unknown,
        _ when page.StartsWith("/provider", StringComparison.Ordinal) => "provider",
        _ when page.StartsWith("/admin", StringComparison.Ordinal) => "admin",
        _ => "customer"
    };

    private static bool IsFrame(ClientErrorFrame? frame) =>
        frame?.File is { } file && FileShape().IsMatch(file)
        // Before the hash: a script's number has up to 8 digits, a phone has 10.
        && file[..^FileEndLength].Count(char.IsAsciiDigit) <= MaximumFileDigits
        && frame.Line is >= 0 and <= MaximumPosition && frame.Column is >= 0 and <= MaximumPosition;

    internal static bool AreSteps(IReadOnlyList<ClientErrorStep?>? steps) =>
        steps is null || (steps.Count <= MaximumSteps && steps.All(IsStep));

    private static bool IsStep(ClientErrorStep? step) =>
        step?.Kind is { } kind && StepKinds.Contains(kind) && step.What is not null
        && step.Status is null or 0 or (>= 100 and <= 599) && step.SecondsBefore is >= 0 and <= MaximumSecondsBefore;

    // Fewer digits than a phone has, so that Name_98450_12345 isn't a name.
    private static bool IsSymbol(string symbol) =>
        SymbolShape().IsMatch(symbol) && symbol.Count(char.IsAsciiDigit) <= MaximumDigits;

    // TryParseExact alone would also take a padded one, however long.
    internal static bool IsId(string id) => id.Length == 36 && Guid.TryParseExact(id, "D", out _);

    private static IReadOnlySet<string> Set(params string[] values) =>
        new HashSet<string>(values, StringComparer.Ordinal);

    // \z, not $, which also matches before a final line break (BUG-015).
    /// <summary>The git commit the web was built from, or <c>local</c>.</summary>
    [GeneratedRegex(@"^([0-9a-f]{40}|local)\z")]
    private static partial Regex ReleaseShape();

    /// <summary>A name in our code. It can't start with a digit, so it is never a phone number.</summary>
    [GeneratedRegex(@"^[a-zA-Z_$][a-zA-Z0-9_$]{0,39}\z")]
    private static partial Regex SymbolShape();

    /// <summary>
    /// One of the scripts Next.js builds, under <c>/_next/static/</c>: a shared one
    /// (<c>chunks/1139-191ea19310c942e3.js</c>) or a page's, in its folder. Each ends in its content's hash of 16
    /// characters.
    /// </summary>
    [GeneratedRegex(@"^chunks/(app/([a-zA-Z\[\]()-]{1,30}/){0,10})?[a-z0-9-]{1,24}[.-][0-9a-f]{16}\.js\z")]
    private static partial Regex FileShape();
}
