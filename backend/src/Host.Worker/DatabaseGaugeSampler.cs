using System.Diagnostics.Metrics;
using Dapper;
using ItsNearby.Infrastructure.Telemetry;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Worker;

/// <summary>
/// Reads the database gauges (<see cref="IDatabaseGaugeSource"/>) every <see cref="SampleInterval"/> and keeps the
/// values in memory; the gauges' callbacks read only that (ST-082 design §11, architect review A-4: a callback runs
/// at each collection and must not query). Only the worker runs it, so N API replicas don't each run the queries;
/// with several worker replicas each reports the same values, and alert rules take <c>max()</c> across them.
/// <list type="bullet">
/// <item>Each source reads in its own read-only transaction under a <see cref="StatementTimeoutMs"/> statement
/// timeout, so a slow or failing source costs its own values only.</item>
/// <item>A source that fails reports nothing until it reads again: no value is better than an old one shown as
/// current. <see cref="SampleAgeGauge"/> says how long ago every source last read, for the staleness alert.</item>
/// <item>Through a database outage the pace stays the same, and the log gets one error when sampling starts to fail
/// and one line when it works again (BUG-016).</item>
/// </list>
/// One loop writes the snapshot and replaces it whole; callbacks on the exporter's thread read the current one.
/// </summary>
public sealed class DatabaseGaugeSampler : BackgroundService
{
    public const string MeterName = "ItsNearby.Worker";
    public const string SampleAgeGauge = "database_gauges_sample_age_seconds";
    internal const int StatementTimeoutMs = 5000;
    internal static readonly TimeSpan SampleInterval = TimeSpan.FromSeconds(60);

    private readonly NpgsqlDataSource _dataSource;
    private readonly IDatabaseGaugeSource[] _sources;
    private readonly IClock _clock;
    private readonly ILogger<DatabaseGaugeSampler> _logger;
    private Snapshot _latest = new(new Dictionary<string, IReadOnlyList<GaugeReading>>(), LastCompleteAt: null);
    // The key of a failed connection among the sources' failures; the constructor refuses a source of this name.
    private const string ConnectionFailure = "<connection>";
    private int _failedSamplesInRow;
    private IReadOnlySet<string> _failing = new HashSet<string>();

    public DatabaseGaugeSampler(NpgsqlDataSource dataSource, IEnumerable<IDatabaseGaugeSource> sources,
        IMeterFactory meters, IClock clock, ILogger<DatabaseGaugeSampler> logger)
    {
        _dataSource = dataSource;
        _sources = sources.ToArray();
        EnsureUnique(_sources.Select(source => source.Name).Append(ConnectionFailure), "source");
        EnsureUnique(_sources.SelectMany(source => source.Gauges).Select(gauge => gauge.Name), "gauge");
        _clock = clock;
        _logger = logger;
        var meter = meters.Create(MeterName);
        foreach (var gauge in _sources.SelectMany(source => source.Gauges))
            meter.CreateObservableGauge(gauge.Name, () => Observe(gauge.Name), gauge.Unit, gauge.Description);
        meter.CreateObservableGauge(SampleAgeGauge, ObserveSampleAge, "s",
            "Seconds since every database gauge was last read.");
    }

    /// <summary>Two sources or gauges of one name would hide each other's values.</summary>
    private static void EnsureUnique(IEnumerable<string> names, string kind)
    {
        if (names.GroupBy(name => name).FirstOrDefault(group => group.Count() > 1) is { } repeated)
            throw new InvalidOperationException($"Two database gauge {kind}s are named '{repeated.Key}'.");
    }

    /// <summary>The clock of the waits between samples; tests replace it.</summary>
    internal TimeProvider WaitTimeProvider { get; init; } = TimeProvider.System;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await SampleAsync(stoppingToken);
            await WaitForNextSampleAsync(stoppingToken);
        }
    }

    /// <summary>One sample of every source. Never throws, so an outage doesn't stop the worker.</summary>
    internal async Task SampleAsync(CancellationToken stoppingToken)
    {
        var now = _clock.UtcNow;
        var readings = new Dictionary<string, IReadOnlyList<GaugeReading>>();
        var failures = new Dictionary<string, Exception>();
        try
        {
            await using var connection = await _dataSource.OpenConnectionAsync(stoppingToken);
            foreach (var source in _sources)
            {
                try
                {
                    readings[source.Name] = await ReadAsync(connection, source, now, stoppingToken);
                }
                catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
                {
                    failures[source.Name] = exception;
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception)
        {
            failures[ConnectionFailure] = exception;
        }
        Volatile.Write(ref _latest, new Snapshot(readings, failures.Count == 0 ? now : _latest.LastCompleteAt));
        Report(failures);
    }

    private static async Task<IReadOnlyList<GaugeReading>> ReadAsync(NpgsqlConnection connection,
        IDatabaseGaugeSource source, DateTimeOffset now, CancellationToken ct)
    {
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            $"SET TRANSACTION READ ONLY; SET LOCAL statement_timeout = {StatementTimeoutMs};",
            transaction: transaction, cancellationToken: ct));
        return await source.ReadAsync(connection, transaction, now, ct);
    }

    /// <summary>
    /// BUG-016: one error when a source (or the connection) starts to fail, even while another already fails, and
    /// one line when every source works again.
    /// </summary>
    private void Report(IReadOnlyDictionary<string, Exception> failures)
    {
        if (failures.Count == 0)
        {
            if (_failedSamplesInRow > 0)
                _logger.LogInformation("Database gauges are read again after {FailedSamples} failed samples",
                    _failedSamplesInRow);
            _failedSamplesInRow = 0;
            _failing = new HashSet<string>();
            return;
        }
        foreach (var (source, failure) in failures.Where(entry => !_failing.Contains(entry.Key)))
            _logger.LogError(failure,
                "Reading the database gauges of {GaugeSource} failed; they report nothing until it works again",
                source);
        _failing = failures.Keys.ToHashSet();
        _failedSamplesInRow++;
    }

    private IEnumerable<Measurement<double>> Observe(string name) =>
        Volatile.Read(ref _latest).Readings.Values.SelectMany(readings => readings)
            .Where(reading => reading.Name == name)
            .Select(reading => new Measurement<double>(reading.Value, reading.Tags));

    private IEnumerable<Measurement<double>> ObserveSampleAge()
    {
        if (Volatile.Read(ref _latest).LastCompleteAt is not { } completeAt) return [];
        return [new Measurement<double>((_clock.UtcNow - completeAt).TotalSeconds)];
    }

    private async Task WaitForNextSampleAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(SampleInterval, WaitTimeProvider, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            // Stopping: the loop condition ends the service.
        }
    }

    /// <summary>The last sample: each source's readings, and when every source last read.</summary>
    private sealed record Snapshot(
        IReadOnlyDictionary<string, IReadOnlyList<GaugeReading>> Readings, DateTimeOffset? LastCompleteAt);
}
