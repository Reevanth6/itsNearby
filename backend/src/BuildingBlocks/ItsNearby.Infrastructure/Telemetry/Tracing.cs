using System.Diagnostics;
using OpenTelemetry;
using OpenTelemetry.Trace;

namespace ItsNearby.Infrastructure.Telemetry;

/// <summary>
/// Our own spans, and the trace context an outbox event or a job carries from the request that wrote it to the worker
/// that runs it (ST-082 §11, architect review A-2).
/// </summary>
public static class TraceContexts
{
    public const string SourceName = "ItsNearby";

    public static readonly ActivitySource Source = new(SourceName);

    /// <summary>The current span as a W3C <c>traceparent</c>, or null outside a span.</summary>
    public static string? Current() =>
        Activity.Current is { IdFormat: ActivityIdFormat.W3C } activity ? activity.Id : null;

    /// <summary>
    /// A span for worker work that links to the stored contexts (not their child: a batch serves several requests, and
    /// a request's trace has ended long before). A recurring job has none and starts its own trace. Null when not
    /// sampled or when telemetry is off.
    /// </summary>
    public static Activity? StartLinked(string name, IEnumerable<string?> traceparents)
    {
        var links = traceparents.OfType<string>().Distinct()
            .Select(traceparent => ActivityContext.TryParse(traceparent, null, out var context) ? context : default)
            .Where(context => context != default).Select(context => new ActivityLink(context)).ToList();
        return Source.StartActivity(name, ActivityKind.Consumer, parentContext: default, links: links);
    }
}

/// <summary>
/// The sampling decision (ST-082 §11, architect review A-3): a child follows its parent in this process; a new trace is
/// kept at <c>Telemetry:TraceSampleRatio</c>. A database or HTTP call with no span around it (the worker's polls, which
/// mostly find nothing) is never a trace of its own, so idle loops spend no quota (A-2).
/// </summary>
public sealed class TelemetrySampler(double ratio) : Sampler
{
    private readonly TraceIdRatioBasedSampler rootSampler = new(ratio);

    public override SamplingResult ShouldSample(in SamplingParameters samplingParameters)
    {
        var parent = samplingParameters.ParentContext;
        if (parent.TraceId != default && !parent.IsRemote)
            return new SamplingResult(parent.TraceFlags.HasFlag(ActivityTraceFlags.Recorded)
                ? SamplingDecision.RecordAndSample : SamplingDecision.Drop);
        if (samplingParameters.Kind == ActivityKind.Client) return new SamplingResult(SamplingDecision.Drop);
        return rootSampler.ShouldSample(samplingParameters);
    }
}

/// <summary>
/// Requests come from the internet, so their <c>traceparent</c> and baggage are not taken (security review S-4,
/// architect review A-3): a client could otherwise choose the trace id, and with it the sampling decision, or join
/// its request to another's trace. Each request starts its own trace. Outgoing calls still carry ours.
/// </summary>
public sealed class UntrustedInboundPropagator : DistributedContextPropagator
{
    private static readonly DistributedContextPropagator Outgoing = CreateW3CPropagator();

    public override IReadOnlyCollection<string> Fields => Outgoing.Fields;

    public override void Inject(Activity? activity, object? carrier, PropagatorSetterCallback? setter) =>
        Outgoing.Inject(activity, carrier, setter);

    public override void ExtractTraceIdAndState(object? carrier, PropagatorGetterCallback? getter,
        out string? traceId, out string? traceState)
    {
        traceId = null;
        traceState = null;
    }

    public override IEnumerable<KeyValuePair<string, string?>>? ExtractBaggage(object? carrier,
        PropagatorGetterCallback? getter) => null;
}

/// <summary>
/// What a span may carry when it leaves (security review S-4, S-5, S-6, S-13, S-14): no full URL or query (search
/// text, coordinates, ticket numbers), the route template as a server span's path and no path at all on a client span
/// (a vendor's path can hold an address or a key), no client address or user agent, no SQL text or summary, no header.
/// Every other text tag, the span's name and its status description go through the log redaction (drop by name,
/// coordinates rounded, phones and emails masked), so a tag a package bump adds can't leave unredacted. A database
/// span is named <see cref="DatabaseSpanName"/>, never by its statement. With the privacy canary configured, each of
/// those texts is shown to its watch first, on the <c>trace</c> surface (security review S-21).
/// </summary>
public sealed class SpanHygieneProcessor(LogRedaction redaction) : BaseProcessor<Activity>
{
    public const string UnmatchedRoute = "(unmatched)";

    public const string DatabaseSpanName = "postgres";

    private static readonly string[] DatabaseSystemTags = ["db.system", "db.system.name"];

    private static readonly string[] RemovedTags =
    [
        "url.full", "url.query", "http.url", "http.target", "client.address", "client.port", "network.peer.address",
        "network.peer.port", "user_agent.original", "http.user_agent", "db.query.text",
        "db.query.summary", "db.statement"
    ];

    private static readonly string[] RemovedTagPrefixes = ["http.request.header.", "http.response.header."];

    public override void OnEnd(Activity data)
    {
        var tagNames = data.TagObjects.Select(tag => tag.Key)
            .Where(name => RemovedTags.Contains(name)
                           || RemovedTagPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal)))
            .ToList();
        foreach (var name in tagNames) data.SetTag(name, null);
        if (data.Kind == ActivityKind.Client) data.SetTag("url.path", null);
        RedactTextTags(data);
        data.DisplayName = NameOf(data);
        if (data.StatusDescription is { } description)
            data.SetStatus(data.Status, redaction.RedactText(description, CanarySurfaces.Trace));
    }

    private void RedactTextTags(Activity data)
    {
        var textTags = data.TagObjects.Where(tag => tag.Value is string).ToList();
        foreach (var tag in textTags)
        {
            var redacted = redaction.RedactValue(tag.Key, tag.Value, CanarySurfaces.Trace);
            if (!Equals(redacted, tag.Value)) data.SetTag(tag.Key, redacted);
        }
    }

    private string NameOf(Activity data)
    {
        if (data.Kind == ActivityKind.Server)
        {
            var route = data.GetTagItem("http.route") as string ?? UnmatchedRoute;
            data.SetTag("url.path", route);
            return $"{data.GetTagItem("http.request.method")} {route}";
        }
        return DatabaseSystemTags.Any(name => data.GetTagItem(name) is not null)
            ? DatabaseSpanName
            : redaction.RedactText(data.DisplayName, CanarySurfaces.Trace);
    }
}

/// <summary>
/// A span's exception event leaves with the redacted message and the stack frames only (security review S-3). Npgsql
/// records each failed command's exception on its span (<see cref="Activity.AddException"/>) with the message as
/// Postgres wrote it, which quotes the refused value; events can't be changed once added, so this listener supplies
/// the event's tags as it is added. It samples nothing itself. One per host, disposed with it. Given the host's
/// <see cref="LogRedaction"/>, the privacy canary's watch reads the message of an exception on a recorded span, which
/// is one that leaves (security review S-21).
/// </summary>
public sealed class ExceptionEventRedaction : IDisposable
{
    private readonly ActivityListener listener;

    public ExceptionEventRedaction(LogRedaction? redaction = null)
    {
        // Every source: the recorder must see Npgsql's and ASP.NET Core's exceptions; it samples nothing, so it is
        // cheap.
        listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.None,
            SampleUsingParentId = (ref ActivityCreationOptions<string> _) => ActivitySamplingResult.None,
            ExceptionRecorder = (span, exception, ref tags) =>
            {
                Func<string, string> redactText = span.Recorded && redaction is not null
                    ? text => redaction.RedactText(text, CanarySurfaces.Trace)
                    : LogRedactor.Redact;
                tags.Add("exception.type", exception.GetType().FullName);
                tags.Add("exception.message", redactText(LogRedactor.MessageTextOf(exception)));
                tags.Add("exception.stacktrace", LogRedactor.RedactException(exception, redactText));
            }
        };
        ActivitySource.AddActivityListener(listener);
    }

    public void Dispose() => listener.Dispose();
}
