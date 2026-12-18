using System.Diagnostics;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.SharedKernel;
using ItsNearby.UnitTests;
using ItsNearby.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using OpenTelemetry;
using OpenTelemetry.Trace;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-082 slice 1 (design §11, architect review A-2): an outbox event and a job carry the traceparent of the request
/// that wrote them; the worker's spans link to it; a poll that finds nothing makes no span; a database span leaves
/// without its SQL text or a value its error quotes (security review S-6). The tests of this collection run one at a
/// time, so the process-wide activity listener sees only this test's spans.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class TraceContextTests : IDisposable
{
    private readonly PostgresFixture _database;
    private readonly TestClock _clock = new();
    private readonly List<Activity> _spans = [];
    private readonly TracerProvider _tracing;
    private readonly ExceptionEventRedaction _exceptionEvents = new();

    public TraceContextTests(PostgresFixture database)
    {
        _database = database;
        _tracing = Sdk.CreateTracerProviderBuilder().SetSampler(new TelemetrySampler(1.0))
            .AddSource(TraceContexts.SourceName).AddNpgsql()
            .AddProcessor(new SpanHygieneProcessor(new LogRedaction(new UserIdHasher(new byte[32]))))
            .AddProcessor(new SimpleActivityExportProcessor(new CapturingExporter(_spans)))
            .Build();
    }

    public void Dispose()
    {
        _tracing.Dispose();
        _exceptionEvents.Dispose();
    }

    [Fact]
    public async Task An_event_carries_its_request_trace_to_the_dispatch_and_the_delivery_spans()
    {
        var eventType = "Test." + UniqueLetters();
        var consumer = new QuietConsumer(eventType);
        string requestTraceparent;
        Guid eventId;
        using (var request = TraceContexts.Source.StartActivity("request", ActivityKind.Server))
        {
            requestTraceparent = request!.Id!;
            eventId = await WriteEventAsync(eventType);
        }

        await CreateDispatcher(consumer).DispatchBatchAsync(CancellationToken.None);
        await RunAllAsync(new EventDeliveryJob(consumer), consumer.Queue);

        Assert.Equal(requestTraceparent, await ReadAsync<string>(
            "SELECT traceparent FROM platform.outbox_events WHERE id = @eventId", new { eventId }));
        Assert.Equal(requestTraceparent, await ReadAsync<string>(
            "SELECT traceparent FROM platform.jobs WHERE payload->>'eventId' = @eventId",
            new { eventId = eventId.ToString() }));
        var requestContext = ActivityContext.Parse(requestTraceparent, null);
        var dispatch = Assert.Single(_spans, span => span.DisplayName == "outbox dispatch");
        Assert.Contains(dispatch.Links, link => link.Context.SpanId == requestContext.SpanId);
        Assert.NotEqual(requestContext.TraceId, dispatch.TraceId);
        var delivery = Assert.Single(_spans, span => span.DisplayName == $"job {EventDeliveries.JobTypeFor(consumer)}");
        Assert.Equal(requestContext.SpanId, Assert.Single(delivery.Links).Context.SpanId);
    }

    [Fact]
    public async Task A_delivery_of_an_event_stored_without_a_traceparent_links_to_the_dispatch_span()
    {
        // NewJob's documented fallback (architect review of slice 1): an event written with telemetry off, or before
        // migration 0053, has no traceparent; its delivery job takes the dispatch span's, so the two still join up.
        var eventType = "Test." + UniqueLetters();
        var consumer = new QuietConsumer(eventType);
        var eventId = await WriteEventAsync(eventType);

        await CreateDispatcher(consumer).DispatchBatchAsync(CancellationToken.None);
        await RunAllAsync(new EventDeliveryJob(consumer), consumer.Queue);

        Assert.Null(await ReadAsync<string>(
            "SELECT traceparent FROM platform.outbox_events WHERE id = @eventId", new { eventId }));
        var dispatch = Assert.Single(_spans, span => span.DisplayName == "outbox dispatch");
        Assert.Equal(dispatch.Id, await ReadAsync<string>(
            "SELECT traceparent FROM platform.jobs WHERE payload->>'eventId' = @eventId",
            new { eventId = eventId.ToString() }));
        var delivery = Assert.Single(_spans, span => span.DisplayName == $"job {EventDeliveries.JobTypeFor(consumer)}");
        Assert.Equal(dispatch.SpanId, Assert.Single(delivery.Links).Context.SpanId);
    }

    [Fact]
    public async Task A_job_queued_outside_a_span_starts_its_own_trace_without_links()
    {
        var handler = new QuietJobHandler();
        await EnqueueAsync(new NewJob(handler.JobType, new { }));

        await RunAllAsync(handler, Jobs.DefaultQueue);

        var job = Assert.Single(_spans, span => span.DisplayName == $"job {handler.JobType}");
        Assert.Empty(job.Links);
        Assert.Equal(default, job.ParentSpanId);
        Assert.Contains(_spans, span => span.Kind == ActivityKind.Client && span.ParentSpanId == job.SpanId);
    }

    [Fact]
    public async Task A_failed_job_marks_its_span_as_an_error()
    {
        var handler = new FailingJobHandler();
        await EnqueueAsync(new NewJob(handler.JobType, new { }));

        await RunAllAsync(handler, Jobs.DefaultQueue);

        var job = Assert.Single(_spans, span => span.DisplayName == $"job {handler.JobType}");
        Assert.Equal(ActivityStatusCode.Error, job.Status);
    }

    [Fact]
    public async Task A_poll_that_finds_nothing_makes_no_span()
    {
        // A-2: the dispatcher and the job runner poll every second; an empty poll would spend the trace quota.
        // Other test hosts may write events meanwhile, so the check is on the shape of what was exported: no lone
        // database call, no dispatch span without events, no span for this runner's type.
        await CreateDispatcher().DispatchBatchAsync(CancellationToken.None);
        _spans.Clear();
        var handler = new QuietJobHandler();

        await CreateDispatcher().DispatchBatchAsync(CancellationToken.None);
        var hasRun = await RunnerFor(handler, Jobs.DefaultQueue)
            .RunNextAsync(new Dictionary<string, IJobHandler> { [handler.JobType] = handler }, CancellationToken.None);

        Assert.False(hasRun);
        lock (_spans)
        {
            Assert.DoesNotContain(_spans, span => span.Kind == ActivityKind.Client && span.ParentSpanId == default);
            Assert.DoesNotContain(_spans, span => span.DisplayName == $"job {handler.JobType}");
            Assert.All(_spans.Where(span => span.DisplayName == "outbox dispatch"),
                span => Assert.True((int)span.GetTagItem("outbox.events")! > 0));
        }
    }

    [Fact]
    public async Task A_database_span_leaves_without_its_sql_text_or_the_value_its_error_quotes()
    {
        // S-6: Postgres quotes the value it refused ("value "9845012345" is out of range").
        using (TraceContexts.Source.StartActivity("request", ActivityKind.Server))
        {
            await using var connection = await _database.DataSource.OpenConnectionAsync();
            await Assert.ThrowsAsync<PostgresException>(() => connection.ExecuteAsync("SELECT '9845012345'::int"));
        }

        var databaseSpans = _spans.Where(span => span.Kind == ActivityKind.Client).ToList();
        var exported = string.Join("\n", databaseSpans.SelectMany(span => span.TagObjects
            .Select(tag => $"{tag.Key}={tag.Value}")
            .Concat(span.Events.SelectMany(spanEvent => spanEvent.Tags.Select(tag => $"{tag.Key}={tag.Value}")))
            .Append(span.DisplayName).Append(span.StatusDescription ?? "")));
        Assert.DoesNotContain("98450", exported);
        Assert.DoesNotContain("SELECT", exported);
        Assert.Contains(databaseSpans, span => span.Status == ActivityStatusCode.Error);
    }

    [Fact]
    public async Task A_database_span_is_named_postgres_and_holds_no_literal_or_table_of_its_query()
    {
        // S-13: Npgsql names a span by its database or its query summary, which names tables and can quote text.
        using (TraceContexts.Source.StartActivity("request", ActivityKind.Server))
        {
            await using var connection = await _database.DataSource.OpenConnectionAsync();
            await connection.ExecuteAsync("SELECT 'SeedShopLiteral' AS shop FROM platform.jobs LIMIT 0");
        }

        var databaseSpans = _spans.Where(span => span.Kind == ActivityKind.Client).ToList();
        var exported = string.Join(" ", databaseSpans.SelectMany(span => span.TagObjects
            .Select(tag => $"{tag.Key}={tag.Value}").Append(span.DisplayName)));
        Assert.NotEmpty(databaseSpans);
        Assert.All(databaseSpans, span => Assert.Equal(SpanHygieneProcessor.DatabaseSpanName, span.DisplayName));
        Assert.DoesNotContain("SeedShopLiteral", exported);
        Assert.DoesNotContain("platform.jobs", exported);
    }

    private OutboxDispatcher CreateDispatcher(params IEventConsumer[] consumers) =>
        new(_database.DataSource, consumers, Queues(), new JobScheduler(new UuidV7Generator(), _clock),
            NullLogger<OutboxDispatcher>.Instance);

    private static JobQueues Queues() => JobQueues.Read(new ConfigurationBuilder()
        .AddInMemoryCollection([KeyValuePair.Create($"{JobQueues.Section}:{Jobs.DefaultQueue}", (string?)"1")])
        .Build());

    private JobRunner RunnerFor(IJobHandler handler, string queue) =>
        new(queue, _database.DataSource, [handler], _clock, new UuidV7Generator(),
            new JobMetrics(TestMeters.Factory, []),
            NullLogger<JobRunner>.Instance);

    private async Task RunAllAsync(IJobHandler handler, string queue)
    {
        var handlers = new Dictionary<string, IJobHandler> { [handler.JobType] = handler };
        var runner = RunnerFor(handler, queue);
        while (await runner.RunNextAsync(handlers, CancellationToken.None)) { }
    }

    private async Task EnqueueAsync(NewJob job)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await new JobScheduler(new UuidV7Generator(), _clock).EnqueueAsync(connection, transaction, job,
            CancellationToken.None);
        await transaction.CommitAsync();
    }

    private async Task<Guid> WriteEventAsync(string eventType)
    {
        var aggregateId = Guid.CreateVersion7();
        await using var connection = await _database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await new OutboxWriter(new UuidV7Generator()).WriteAsync(connection, transaction, eventType, "Test",
            aggregateId, new { aggregateId }, Guid.CreateVersion7());
        var eventId = await connection.ExecuteScalarAsync<Guid>(
            "SELECT id FROM platform.outbox_events WHERE aggregate_id = @aggregateId", new { aggregateId },
            transaction);
        await transaction.CommitAsync();
        return eventId;
    }

    private async Task<T?> ReadAsync<T>(string sql, object parameters)
    {
        await using var connection = await _database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<T>(sql, parameters);
    }

    private sealed class QuietConsumer(string eventType) : IEventConsumer
    {
        public string ConsumerName { get; } = $"trace-{eventType}";
        public IReadOnlySet<string> EventTypes { get; } = new HashSet<string> { eventType };
        public string Queue => Jobs.DefaultQueue;
        public Task HandleAsync(EventDelivery delivery, CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class QuietJobHandler : IJobHandler
    {
        public string JobType { get; } = "test.trace." + UniqueLetters();

        public Task HandleAsync(JobExecution job, CancellationToken ct) =>
            job.Connection.ExecuteAsync(new CommandDefinition("SELECT 1", transaction: job.Transaction,
                cancellationToken: ct));
    }

    private sealed class FailingJobHandler : IJobHandler
    {
        public string JobType { get; } = "test.trace." + UniqueLetters();

        public Task HandleAsync(JobExecution job, CancellationToken ct) =>
            throw new InvalidOperationException("The test handler fails.");
    }

    private sealed class CapturingExporter(List<Activity> spans) : BaseExporter<Activity>
    {
        public override ExportResult Export(in Batch<Activity> batch)
        {
            lock (spans)
                foreach (var span in batch) spans.Add(span);
            return ExportResult.Success;
        }
    }

    // Letters only: span names are redacted (SpanHygieneProcessor, S-13) and a uuid's text holds digit runs the
    // redactor masks, so the test could not find its own span by name.
    private static string UniqueLetters() => string.Concat(Guid.NewGuid().ToString("N")
        .Select(digit => (char)('a' + Convert.ToInt32(digit.ToString(), 16))));
}
