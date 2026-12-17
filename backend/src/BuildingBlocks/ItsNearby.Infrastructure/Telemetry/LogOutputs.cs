using System.Diagnostics;
using System.Text;
using System.Text.Json;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Console;
using OpenTelemetry;
using OpenTelemetry.Logs;

namespace ItsNearby.Infrastructure.Telemetry;

/// <summary>
/// Hands the logger factory's scopes to <see cref="RedactingLogProcessor"/>. The OTLP exporter would send scopes as
/// they were pushed (they can't be changed on the record), so it runs without them and the processor adds them,
/// redacted, as attributes (architect review A-1 (b)). Logs nothing itself.
/// </summary>
public sealed class LogScopeSource : ILoggerProvider, ISupportExternalScope
{
    /// <summary>Set by the logger factory when the host starts.</summary>
    public IExternalScopeProvider? Scopes { get; private set; }

    public void SetScopeProvider(IExternalScopeProvider scopeProvider) => Scopes = scopeProvider;

    public ILogger CreateLogger(string categoryName) => NullLogger.Instance;

    public void Dispose()
    {
        // Nothing to release: it holds the factory's scope provider, which the factory owns.
    }
}

/// <summary>
/// Redacts each record before the OTLP exporter sees it (ARC-09.1, ST-082 §11). It runs on the logging thread, before
/// the batch exporter queues the record, so the scopes read here are the call's own.
/// </summary>
public sealed class RedactingLogProcessor(LogRedaction redaction, LogScopeSource scopes) : BaseProcessor<LogRecord>
{
    public const string ModuleAttribute = "module";

    public override void OnEnd(LogRecord data)
    {
        var template = data.Attributes?.FirstOrDefault(value => value.Key == LogRedaction.OriginalFormat).Value;
        var redacted = redaction.Redact(data.CategoryName!, data.Attributes, data.FormattedMessage,
            scopes.Scopes, data.Exception);
        var attributes = new List<KeyValuePair<string, object?>>(redacted.Attributes)
        {
            new(ModuleAttribute, redacted.Module)
        };
        attributes.AddRange(redacted.Scopes);
        data.Attributes = attributes;
        data.FormattedMessage = redacted.Message;
        // The body is the template, which holds no values; any other body is the message, so it is redacted too.
        if (!Equals(data.Body, template)) data.Body = redacted.Message;
        if (data.Exception is { } exception) data.Exception = new RedactedException(exception, redacted.Exception!);
    }
}

/// <summary>
/// Stands in for an exception on its way to the exporter, which writes its type, message and <c>ToString()</c>:
/// all three carry only the redacted text (security review S-3).
/// </summary>
public sealed class RedactedException(Exception original, string redactedText)
    : Exception(original.GetType().FullName + ": " + LogRedactor.RedactMessage(original))
{
    public override string? StackTrace => original.StackTrace;

    public override string ToString() => redactedText;
}

/// <summary>
/// The JSON console outside Development (ARC-09.1): one object per line with <c>correlationId</c>, <c>traceId</c>,
/// <c>spanId</c>, <c>module</c> and the hashed <c>userId</c>, through the same <see cref="LogRedaction"/> as OTLP.
/// </summary>
public sealed class JsonLogFormatter(LogRedaction redaction, IClock clock) : ConsoleFormatter(FormatterName)
{
    public const string FormatterName = "itsnearby-json";

    // Top-level fields in this spelling, whichever spelling the scope used (the job runner's is CorrelationId).
    private static readonly string[] TopLevelScopeKeys = ["correlationId", "userId"];

    public override void Write<TState>(in LogEntry<TState> logEntry, IExternalScopeProvider? scopeProvider,
        TextWriter textWriter)
    {
        var values = logEntry.State as IEnumerable<KeyValuePair<string, object?>>;
        var redacted = redaction.Redact(logEntry.Category, values,
            logEntry.Formatter(logEntry.State, null), scopeProvider, logEntry.Exception);
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
            WriteRecord(json, logEntry.LogLevel, logEntry.Category, redacted, clock.UtcNow);
        textWriter.WriteLine(Encoding.UTF8.GetString(buffer.ToArray()));
    }

    private static void WriteRecord(Utf8JsonWriter json, LogLevel level, string category, RedactedLogRecord redacted,
        DateTimeOffset timestamp)
    {
        json.WriteStartObject();
        json.WriteString("timestamp", timestamp);
        json.WriteString("level", level.ToString());
        json.WriteString("category", category);
        json.WriteString(RedactingLogProcessor.ModuleAttribute, redacted.Module);
        json.WriteString("message", redacted.Message);
        if (Activity.Current is { } activity)
        {
            json.WriteString("traceId", activity.TraceId.ToHexString());
            json.WriteString("spanId", activity.SpanId.ToHexString());
        }
        foreach (var scope in redacted.Scopes)
            if (TopLevelKeyOf(scope.Key) is { } key) json.WriteString(key, LogTemplate.TextOf(scope.Value));
        json.WriteStartObject("attributes");
        var otherScopes = redacted.Scopes.Where(scope => TopLevelKeyOf(scope.Key) is null);
        foreach (var value in redacted.Attributes.Concat(otherScopes))
            json.WriteString(value.Key, LogTemplate.TextOf(value.Value));
        json.WriteEndObject();
        if (redacted.Exception is { } exception) json.WriteString("exception", exception);
        json.WriteEndObject();
    }

    private static string? TopLevelKeyOf(string scopeKey) =>
        TopLevelScopeKeys.FirstOrDefault(key => key.Equals(scopeKey, StringComparison.OrdinalIgnoreCase));
}
