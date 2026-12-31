using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Analytics;

/// <summary>
/// The app's half of <see cref="ClientErrorEndpoint"/> (ST-088 design §9.4): counts a report and writes its line, which
/// holds the app's checked fields only.
/// </summary>
internal static class AndroidErrorReports
{
    /// <summary>Stricter than the web's: a field we don't have, or a number sent as text, refuses the report.</summary>
    public static readonly JsonSerializerOptions ReadJson = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.Strict,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    /// <summary>For a report that <see cref="AndroidErrorRules.ProblemOf"/> found nothing wrong with.</summary>
    public static void Record(string address, ClientErrorServices services, AndroidErrorRequest report)
    {
        services.Metrics.Record(report.Kind!, AndroidErrorRules.Platform);
        var screen = AndroidErrorRules.ScreenOf(report.Route);
        if (services.Quotas.Android.TryTake(FaultOf(address, report, screen))) Log(services, report, screen);
    }

    /// <summary>
    /// A crash has no place in the code, so its build and Android version tell it from another: without them the
    /// crashes of an old build would hide the new one's.
    /// </summary>
    private static ReportedFault FaultOf(string address, AndroidErrorRequest report, string screen)
    {
        var listed = string.Join('|', screen, report.Kind, report.Name, report.Problem);
        var rest = AndroidErrorRules.ExitKinds.Contains(report.Kind!)
            ? $"{report.Release}|{report.AndroidVersion}"
            : $"{report.Frames?.FirstOrDefault()}";
        return new ReportedFault(address, listed, $"{listed}|{rest}");
    }

    private static void Log(ClientErrorServices services, AndroidErrorRequest report, string screen)
    {
        var details = JsonSerializer.Serialize(new
        {
            report.Release, report.AndroidVersion, report.Problem,
            Frames = report.Frames?.Select(frame => AndroidErrorRules.FrameOf(frame!)),
            Steps = report.Steps?.Select(step => step! with { What = KnownPlaceOf(step, services.Calls) }),
            report.IsSignedIn
        }, ClientErrorEndpoint.LogJson);
        Guid? failedCall = report.CorrelationId is { } id ? Guid.Parse(id) : null;
        services.Logger.LogWarning("App fault {Kind} {ErrorName} on {Page}, failed call {FailedCallId}: {Details}",
            report.Kind, report.Name, screen, failedCall, details);
    }

    private static string KnownPlaceOf(ClientErrorStep step, KnownCalls calls) =>
        step.Kind == "page" ? AndroidErrorRules.ScreenOf(step.What) : calls.KnownOrUnknown(step.What!);
}
