using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace ItsNearby.Infrastructure.Telemetry;

/// <summary>
/// ST-082 slice 2 (design §5, §11; architect review A-4, A-6, A-8): our own instruments. Every meter is named
/// <c>ItsNearby.…</c>, which the OpenTelemetry provider exports (<c>AddMeter("ItsNearby.*")</c>), and is made by the
/// host's <see cref="IMeterFactory"/>, so a test host's instruments are its own. Instrument names are ReqSec's
/// Prometheus spelling (ARC-04.10, ARC-06.1): lower case with underscores, and a counter's name ends in <c>_total</c>,
/// except ARC-04.10's <c>dead_letter_count</c>, which Prometheus shows as <c>dead_letter_count_total</c>. Label values
/// come from code, never from a request or a row: no user, business or staff ids (design §5).
/// </summary>
public static class MetricTags
{
    public static KeyValuePair<string, object?> Of(string name, string value) => new(name, value);
}

/// <summary>One of the worker's database gauges: its name, unit and what it says.</summary>
public sealed record GaugeDefinition(string Name, string Unit, string Description);

/// <summary>A gauge's value for one set of labels, as a sample read it.</summary>
public sealed record GaugeReading(string Name, double Value, IReadOnlyList<KeyValuePair<string, object?>> Tags)
{
    public static GaugeReading Of(string name, double value, params KeyValuePair<string, object?>[] tags) =>
        new(name, value, tags);
}

/// <summary>
/// Gauges read from the database (architect review A-4). Only the worker reports them, from one sampler every 60 s
/// that keeps what it read in memory; the instruments' callbacks read that, never the database. A module implements
/// this for its own tables and registers it in its worker part; each read runs in a read-only transaction with a short
/// statement timeout and must use an index the source's comment names.
/// </summary>
public interface IDatabaseGaugeSource
{
    /// <summary>For the log, when a sample fails.</summary>
    string Name { get; }

    IReadOnlyList<GaugeDefinition> Gauges { get; }

    Task<IReadOnlyList<GaugeReading>> ReadAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        DateTimeOffset now, CancellationToken ct);
}

public static class MetricRegistration
{
    /// <summary>
    /// Registers <typeparamref name="T"/> and makes it when the host starts, not at its first use: its instruments
    /// then exist from the start, gauges report and counters report 0 (so <c>increase()</c> sees their first event).
    /// Adds the meter factory too, which the hosts already have (<c>AddMetrics</c> adds it once).
    /// </summary>
    public static IServiceCollection AddInstrumentsAtStart<T>(this IServiceCollection services) where T : class =>
        services.AddMetrics().AddSingleton<T>().AddSingleton<IHostedService>(provider =>
        {
            // Hosted services are made when the host starts, before any request.
            provider.GetRequiredService<T>();
            return new InstrumentsAtStart();
        });

    private sealed class InstrumentsAtStart : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
