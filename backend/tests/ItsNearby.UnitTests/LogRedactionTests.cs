using System.Diagnostics;
using System.Text.Json;
using ItsNearby.Infrastructure.Telemetry;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenTelemetry;
using OpenTelemetry.Logs;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-082 slice 1 (design §11; architect review A-1 (a), (b)): the one redaction step both log outputs take, the JSON
/// console formatter and the OTLP log processor.
/// </summary>
[Collection(TraceListenerTests.Name)]
public sealed class LogRedactionTests
{
    private static readonly byte[] Key = "unit-test-user-id-hash-key-not-a-secret-0123"u8.ToArray();
    private static readonly Guid UserId = Guid.Parse("0193b2c4-5d6e-7f80-9a1b-2c3d4e5f6a7b");
    private readonly LogRedaction redaction = new(new UserIdHasher(Key));

    public static TheoryData<string, object?, object?> Values => new()
    {
        { "Note", null, null },
        { "AddressLine1", "12 MG Road", LogRedactor.Redacted },
        { "lat", 12.971234, 12.971 },
        { "Note", "call 9845012345", "call +91XXXXXX2345" },
        { "Count", 42, 42 },
        { "IsOpen", true, true },
        { "Kind", LogLevel.Warning, LogLevel.Warning },
        { "Amount", 9845012345L, "+91XXXXXX2345" },
        { "Price", 12.5m, "12.5" },
        { "Phones", new[] { "9845012345", "short" }, "+91XXXXXX2345, short" },
        { "Thing", new NullText(), "" }
    };

    [Theory]
    [MemberData(nameof(Values))]
    public void A_value_is_redacted_by_its_name_then_by_its_text(string name, object? value, object? expected)
    {
        var redacted = redaction.RedactValue(name, value);

        if (expected is double number) Assert.Equal(number, (double)redacted!, 6);
        else Assert.Equal(expected, redacted);
    }

    [Fact]
    public void A_user_id_leaves_as_its_keyed_hash()
    {
        // DEC-049 Q6, S-11.
        var hashed = redaction.RedactValue("StaffUserId", UserId);

        Assert.Matches("^[0-9a-f]{64}$", (string)hashed!);
        Assert.Equal(hashed, redaction.RedactValue("userId", UserId.ToString()));
        Assert.NotEqual(hashed, new UserIdHasher(new byte[32]).HashOf(UserId));
        Assert.Equal(LogRedactor.Redacted, redaction.RedactValue("userId", "not-a-uuid"));
        Assert.Equal(LogRedactor.Redacted, redaction.RedactValue("userId", 42));
    }

    [Fact]
    public void The_message_is_rendered_again_from_the_redacted_values()
    {
        // A dropped value can't survive in the formatted message.
        var values = redaction.RedactValues(Template("Claim {Contact} at {Lat:0.0000} for {Note}",
            ("Contact", "ravi contact"), ("Lat", 12.971234), ("Note", "9845012345")));

        Assert.Equal("Claim [redacted] at 12.9710 for +91XXXXXX2345", redaction.MessageOf(values, "ignored"));
        Assert.Equal("raw +91XXXXXX2345", redaction.MessageOf([], "raw 9845012345"));
        Assert.Equal("", redaction.MessageOf([], null));
    }

    [Fact]
    public void A_template_renders_like_the_logger_does()
    {
        var values = Template("{{literal}} {A} {B:0.00} {C} {D} } {E", ("A", null), ("B", 1.5), ("C", true),
            ("D", new NullText()));

        Assert.Equal("{literal} (null) 1.50 True  } {E", LogTemplate.Render((string)values[^1].Value!, values));
        Assert.Equal("{A} and {B}", LogTemplate.Render("{A} and {B}", []));
    }

    [Fact]
    public void Scopes_are_redacted_whatever_their_shape()
    {
        var scopes = new LoggerExternalScopeProvider();
        using (scopes.Push(new Dictionary<string, object?> { ["correlationId"] = UserId, ["addressLine1"] = "home" }))
        using (scopes.Push(Template("Job {JobId}", ("JobId", 7))))
        using (scopes.Push("free text 9845012345"))
        using (scopes.Push(null))
        {
            var redacted = redaction.RedactScopes(scopes);

            Assert.Equal(
                [
                    new("correlationId", UserId), new("addressLine1", LogRedactor.Redacted), new("JobId", 7),
                    new("scope", "free text +91XXXXXX2345")
                ],
                redacted);
        }
        Assert.Empty(redaction.RedactScopes(null));
    }

    [Theory]
    [InlineData("ItsNearby.Modules.Search.SearchService", "Search")]
    [InlineData("ItsNearby.Worker.JobRunner", "Worker")]
    [InlineData("Microsoft.AspNetCore.Hosting.Diagnostics", "Microsoft.AspNetCore")]
    [InlineData("Program", "Program")]
    public void The_module_comes_from_the_logger_category(string category, string module) =>
        Assert.Equal(module, LogRedaction.ModuleOf(category));

    [Fact]
    public void The_json_console_writes_one_redacted_object_with_the_ids()
    {
        // ARC-09.1: correlationId, traceId, spanId, module and the hashed userId on every line.
        var formatter = new JsonLogFormatter(redaction, new SettableClock());
        var scopes = new LoggerExternalScopeProvider();
        using var source = new ActivitySource(nameof(LogRedactionTests));
        using var listener = SampleAll(source.Name);
        using var activity = source.StartActivity("request")!;
        using var correlation = scopes.Push(new Dictionary<string, object?>
        {
            ["correlationId"] = UserId, ["userId"] = UserId, ["JobId"] = 3
        });
        var output = new StringWriter();
        var state = Template("Sent to {Note}", ("Note", "9845012345"));

        formatter.Write(new LogEntry<IReadOnlyList<KeyValuePair<string, object?>>>(LogLevel.Warning,
            "ItsNearby.Modules.Identity.OtpDispatch", default, state, new InvalidOperationException("at 9845012345"),
            (_, _) => "Sent to 9845012345"), scopes, output);

        var line = JsonDocument.Parse(output.ToString()).RootElement;
        Assert.Equal(("Warning", "Identity", "Sent to +91XXXXXX2345"), (line.GetProperty("level").GetString(),
            line.GetProperty("module").GetString(), line.GetProperty("message").GetString()));
        Assert.Equal(activity.TraceId.ToHexString(), line.GetProperty("traceId").GetString());
        Assert.Equal(activity.SpanId.ToHexString(), line.GetProperty("spanId").GetString());
        Assert.Equal(UserId.ToString(), line.GetProperty("correlationId").GetString());
        Assert.Equal(new UserIdHasher(Key).HashOf(UserId), line.GetProperty("userId").GetString());
        Assert.Equal("3", line.GetProperty("attributes").GetProperty("JobId").GetString());
        Assert.Equal("+91XXXXXX2345", line.GetProperty("attributes").GetProperty("Note").GetString());
        Assert.Equal("System.InvalidOperationException: at +91XXXXXX2345", line.GetProperty("exception").GetString());
        Assert.DoesNotContain("9845012345", output.ToString());
    }

    [Fact]
    public void The_json_console_stamps_each_line_with_the_hosts_clock()
    {
        // ST-082 slice 1 review: the timestamp comes from IClock, so it can be pinned.
        var output = new StringWriter();
        var clock = new SettableClock { UtcNow = new DateTimeOffset(2026, 12, 17, 9, 30, 0, TimeSpan.Zero) };

        new JsonLogFormatter(redaction, clock).Write(new LogEntry<string>(LogLevel.Information, "Program", default,
            "started", null, (state, _) => state), null, output);

        Assert.Equal("2026-12-17T09:30:00+00:00",
            JsonDocument.Parse(output.ToString()).RootElement.GetProperty("timestamp").GetString());
    }

    [Fact]
    public void The_hosts_listen_address_is_kept_and_an_address_elsewhere_is_dropped()
    {
        // The hosting lifetime's "Now listening on: {address}" is the server's own URL; any other address field is
        // still dropped by name, and the kept one still goes through the patterns.
        var listening = Template("Now listening on: {address}", ("address", "http://[::]:8080"));
        var phoneAsAddress = Template("Now listening on: {address}", ("address", "9845012345"));

        var kept = redaction.Redact("Microsoft.Hosting.Lifetime", listening, null, null, null);
        var masked = redaction.Redact("Microsoft.Hosting.Lifetime", phoneAsAddress, null, null, null);
        var elsewhere = redaction.Redact("ItsNearby.Modules.Provider.BranchService", listening, null, null, null);
        var notText = redaction.Redact("Microsoft.Hosting.Lifetime",
            Template("Now listening on: {address}", ("address", 8080)), null, null, null);
        // S-18: the hosting lifetime's category with another template is not the host's listen URL.
        var otherTemplate = redaction.Redact("Microsoft.Hosting.Lifetime",
            Template("Shop at {address}", ("address", "12 MG Road")), null, null, null);

        Assert.Equal("Now listening on: http://[::]:8080", kept.Message);
        Assert.Equal("Now listening on: +91XXXXXX2345", masked.Message);
        Assert.Equal("Now listening on: [redacted]", elsewhere.Message);
        Assert.Equal("Now listening on: [redacted]", notText.Message);
        Assert.Equal("Shop at [redacted]", otherTemplate.Message);
    }

    [Fact]
    public void The_json_console_writes_a_record_outside_a_span_and_without_values()
    {
        var output = new StringWriter();

        new JsonLogFormatter(redaction, new SettableClock()).Write(new LogEntry<string>(LogLevel.Information,
            "Program", default, "raw 9845012345", null, (state, _) => state), null, output);

        var line = JsonDocument.Parse(output.ToString()).RootElement;
        Assert.Equal("raw +91XXXXXX2345", line.GetProperty("message").GetString());
        Assert.False(line.TryGetProperty("traceId", out _));
        Assert.False(line.TryGetProperty("exception", out _));
    }

    [Fact]
    public void The_otlp_processor_redacts_values_message_body_scopes_and_exception()
    {
        var exported = new List<(string? Message, object? Body, List<KeyValuePair<string, object?>> Attributes,
            string? Exception, string? ExceptionMessage)>();
        var scopeSource = new LogScopeSource();
        using var factory = LoggerFactory.Create(logging => logging.AddProvider(scopeSource).AddOpenTelemetry(otel =>
        {
            otel.IncludeFormattedMessage = true;
            otel.AddProcessor(new RedactingLogProcessor(redaction, scopeSource));
            otel.AddProcessor(new SimpleLogRecordExportProcessor(new Exporter(record => exported.Add((
                record.FormattedMessage, record.Body, [.. record.Attributes!], record.Exception?.ToString(),
                record.Exception?.Message)))));
        }));
        var logger = factory.CreateLogger("ItsNearby.Modules.Support.Grievances");

        using (logger.BeginScope(new Dictionary<string, object> { ["contactValue"] = "ravi@example.com" }))
            logger.LogWarning(new InvalidOperationException("for 9845012345"), "Ticket {Description}", "home");
        logger.Log(LogLevel.Information, default, "raw 9845012345", null, (state, _) => state);

        var (message, body, attributes, exception, exceptionMessage) = exported[0];
        Assert.Equal(("Ticket [redacted]", "Ticket {Description}"), (message, body));
        Assert.Contains(new("Description", LogRedactor.Redacted), attributes);
        Assert.Contains(new("contactValue", LogRedactor.Redacted), attributes);
        Assert.Contains(new(RedactingLogProcessor.ModuleAttribute, "Support"), attributes);
        Assert.Equal("System.InvalidOperationException: for +91XXXXXX2345", exception);
        Assert.Equal("System.InvalidOperationException: for +91XXXXXX2345", exceptionMessage);
        Assert.Equal(("raw +91XXXXXX2345", "raw +91XXXXXX2345"), (exported[1].Message, exported[1].Body));
        Assert.Null(exported[1].Exception);
        scopeSource.Dispose();
        Assert.Same(NullLogger.Instance, scopeSource.CreateLogger("any"));
    }

    [Fact]
    public void A_redacted_exception_keeps_the_original_stack_frames()
    {
        Exception original;
        try { throw new InvalidOperationException("for 9845012345"); }
        catch (InvalidOperationException thrown) { original = thrown; }

        var redacted = new RedactedException(original, "text");

        Assert.Equal(original.StackTrace, redacted.StackTrace);
        Assert.NotNull(redacted.StackTrace);
    }

    private static List<KeyValuePair<string, object?>> Template(string template,
        params (string Name, object? Value)[] values) =>
        [.. values.Select(value => new KeyValuePair<string, object?>(value.Name, value.Value)),
            new(LogRedaction.OriginalFormat, template)];

    private static ActivityListener SampleAll(string sourceName)
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == sourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private sealed class NullText
    {
        public override string? ToString() => null;
    }

    private sealed class Exporter(Action<LogRecord> onExport) : BaseExporter<LogRecord>
    {
        public override ExportResult Export(in Batch<LogRecord> batch)
        {
            foreach (var record in batch) onExport(record);
            return ExportResult.Success;
        }
    }
}
