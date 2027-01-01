using System.Text.RegularExpressions;

namespace ItsNearby.Modules.Analytics;

/// <summary>
/// A fault in the Android app, or that Android closed it (ST-088 design §9.2, DEC-118). A field that isn't here is
/// refused, so nothing reaches the log unchecked; <see cref="AndroidErrorRules"/> checks the rest.
/// </summary>
public sealed record AndroidErrorRequest(string? Kind, string? Name, string? Release, int? AndroidVersion)
{
    /// <summary>What sent the report here: <see cref="AndroidErrorRules.Platform"/>.</summary>
    public string? Platform { get; init; }
    public string? Route { get; init; }
    public string? Problem { get; init; }
    public IReadOnlyList<AndroidErrorFrame?>? Frames { get; init; }
    public IReadOnlyList<ClientErrorStep?>? Steps { get; init; }
    public string? CorrelationId { get; init; }
    public bool? IsSignedIn { get; init; }
}

/// <summary>A place in the app's own code. A release build prints no column, and now and then no line.</summary>
public sealed record AndroidErrorFrame(string? File, int? Line);

/// <summary>
/// What the app may say, as <see cref="ClientErrorRules"/> for the web. <b>The lists only grow:</b> people keep an old
/// version of the app for months, and a word it sends that is missing here is a fault nobody hears of (design §9.4).
/// The app's tests compare its lists with these (<c>fault_contract_test.dart</c>).
/// </summary>
public static partial class AndroidErrorRules
{
    /// <summary>The value of <c>platform</c>, and the app's surface in the counter.</summary>
    public const string Platform = "android";
    private const int OldestVersion = 21;
    private const int NewestVersion = 99;
    private const int MaximumLine = 99_999;
    private const int MaximumFileDigits = 4;

    /// <summary>Android closed the app: that it happened is all the app knows.</summary>
    public static readonly IReadOnlySet<string> ExitKinds = Set("crash", "native-crash", "freeze");

    /// <summary>An error in the app's own code, which stayed open.</summary>
    public static readonly IReadOnlySet<string> CodeKinds = Set("framework", "uncaught", "handled");

    public static readonly IReadOnlySet<string> Names = Set("TypeError", "FormatException", "StateError", "RangeError",
        "ArgumentError", "UnsupportedError", "NoSuchMethodError", "ConcurrentModificationError", "AssertionError",
        "StackOverflowError", "OutOfMemoryError", "TimeoutException", "FileSystemException", "PlatformException",
        "MissingPluginException", "FlutterError", ClientErrorRules.Other);

    /// <summary>What the app recognised in Dart's own message; the message itself is never sent.</summary>
    public static readonly IReadOnlySet<string> Problems = Set("null-check", "wrong-type", "no-element",
        "too-many-elements");

    /// <summary>The app's screens, by the names its routes have.</summary>
    public static readonly IReadOnlySet<string> Screens = Set("home", "categories", "category", "search", "results",
        "location", "business", "offers", "offer", "report", "sign-in", "legal", "today", "hours", "special-days",
        "special-day", "live-status", "claim", "appeal", "reply");

    /// <summary>Where the app's code is, from <c>lib/</c>; <c>main.dart</c> is in none.</summary>
    public static readonly IReadOnlySet<string> Folders = Set("core", "core/faults", "core/location", "core/look",
        "core/offers", "core/profile", "core/provider", "core/report", "core/search", "features/account",
        "features/customer", "features/customer/location", "features/customer/offers", "features/customer/profile",
        "features/customer/report", "features/customer/results", "features/customer/search", "features/provider/claim",
        "features/provider/common", "features/provider/hours", "features/provider/special", "features/provider/status",
        "features/provider/today", "l10n/generated");

    /// <summary>The field that breaks a rule, or null. Only its name is ever logged, never what it held.</summary>
    public static string? ProblemOf(AndroidErrorRequest report)
    {
        var isExit = report.Kind is { } kind && ExitKinds.Contains(kind);
        if (!isExit && (report.Kind is null || !CodeKinds.Contains(report.Kind))) return "kind";
        if (report.Name is null || !Names.Contains(report.Name)) return "name";
        if (report.AndroidVersion is null or < OldestVersion or > NewestVersion) return "androidVersion";
        var isUnknownBuild = isExit && report.Release == ClientErrorRules.Unknown;
        if (!isUnknownBuild && (report.Release is null || !ReleaseShape().IsMatch(report.Release))) return "release";
        return isExit ? ExtraOf(report) : DetailProblemOf(report);
    }

    /// <summary>The screen if we know it, else unknown: the app may be newer than this API.</summary>
    public static string ScreenOf(string? route) =>
        route is not null && Screens.Contains(route) ? route : ClientErrorRules.Unknown;

    /// <summary>
    /// The place, with its file only when it is in a folder of ours: anyone can send a report, and a path is the
    /// sender's text (security M-16).
    /// </summary>
    public static AndroidErrorFrame FrameOf(AndroidErrorFrame frame)
    {
        var end = frame.File!.LastIndexOf('/');
        return end < 0 || Folders.Contains(frame.File[..end]) ? frame : frame with { File = ClientErrorRules.Unknown };
    }

    /// <summary>What a crash carries beyond the fields it has, or null.</summary>
    private static string? ExtraOf(AndroidErrorRequest report)
    {
        if (report.Name != ClientErrorRules.Other) return "name";
        if (report.Route is not null) return "route";
        if (report.Problem is not null) return "problem";
        if (report.Frames is not null) return "frames";
        if (report.Steps is not null) return "steps";
        if (report.CorrelationId is not null) return "correlationId";
        return report.IsSignedIn is not null ? "isSignedIn" : null;
    }

    private static string? DetailProblemOf(AndroidErrorRequest report)
    {
        if (report.Problem is { } problem && !Problems.Contains(problem)) return "problem";
        if (report.CorrelationId is { } id && !ClientErrorRules.IsId(id)) return "correlationId";
        if (report.Frames is { } frames && (frames.Count > ClientErrorRules.MaximumFrames || !frames.All(IsFrame)))
            return "frames";
        return ClientErrorRules.AreSteps(report.Steps) ? null : "steps";
    }

    private static bool IsFrame(AndroidErrorFrame? frame) =>
        frame?.File is { } file && FileShape().IsMatch(file)
        // Fewer digits than a phone has, in the whole path.
        && file.Count(char.IsAsciiDigit) <= MaximumFileDigits
        && frame.Line is null or (>= 1 and <= MaximumLine);

    private static IReadOnlySet<string> Set(params string[] values) =>
        new HashSet<string>(values, StringComparer.Ordinal);

    // \z, not $, which also matches before a final line break (BUG-015).
    /// <summary>The git commit the app was built from.</summary>
    [GeneratedRegex(@"^[0-9a-f]{40}\z")]
    private static partial Regex ReleaseShape();

    /// <summary>A file of ours, from <c>lib/</c>.</summary>
    [GeneratedRegex(@"^(main|(core|features|l10n)(/[a-z0-9_]{1,40}){1,5})\.dart\z")]
    private static partial Regex FileShape();
}
