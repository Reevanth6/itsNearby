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
    /// <summary>What a label holds in place of a value that isn't a word from code.</summary>
    public const string Refused = "refused";

    private const int MaxValueLength = 64;
    private const int MaxDigitRun = 4;

    /// <summary>
    /// A label. Its value must be a constant or come from a fixed set in code (a schedule's type, a queue name, an
    /// enum), never from a request, a row or an exception (security review S-19, developer notes). As a net, a value
    /// that isn't a short lower-case word (<c>a-z 0-9 _ . -</c>), or that holds a uuid or a run of more than
    /// <see cref="MaxDigitRun"/> digits (a phone, an id, a coordinate), leaves as <see cref="Refused"/>.
    /// </summary>
    public static KeyValuePair<string, object?> Of(string name, string value) =>
        new(name, IsWordFromCode(value) ? value : Refused);

    private static bool IsWordFromCode(string value)
    {
        if (value.Length is 0 or > MaxValueLength || Guid.TryParse(value, out _)) return false;
        var digitRun = 0;
        foreach (var character in value)
        {
            var isAllowed = character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_' or '.' or '-';
            digitRun = character is >= '0' and <= '9' ? digitRun + 1 : 0;
            if (!isAllowed || digitRun > MaxDigitRun) return false;
        }
        return true;
    }
}

/// <summary>
/// Instruments whose series are written at 0 when the host starts, so a rule on <c>increase()</c> sees the first
/// event and a rule on "no success" has a series to read (ST-082 slice 3). The zeros go out from
/// <see cref="MetricRegistration.AddInstrumentsAtStart{T}"/>'s start, after the OpenTelemetry provider's: a measurement
/// made before the provider listens is lost, and hosted services are all built before any starts.
/// </summary>
public interface IStartsAtZero
{
    void RecordZeros();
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
    /// then exist from the start, gauges report and, for an <see cref="IStartsAtZero"/>, counters report 0 (so
    /// <c>increase()</c> sees their first event). The zeros are written in this service's start, which runs after the
    /// OpenTelemetry provider's (registered first by <c>AddItsNearbyTelemetry</c>); written while the hosted services
    /// are built, they were lost (found in slice 3 against the local Prometheus). Adds the meter factory too, which
    /// the hosts already have (<c>AddMetrics</c> adds it once).
    /// </summary>
    public static IServiceCollection AddInstrumentsAtStart<T>(this IServiceCollection services) where T : class =>
        services.AddMetrics().AddSingleton<T>()
            .AddSingleton<IHostedService>(provider => new InstrumentsAtStart(() => provider.GetRequiredService<T>()));

    private sealed class InstrumentsAtStart(Func<object> instruments) : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken)
        {
            if (instruments() is IStartsAtZero startsAtZero) startsAtZero.RecordZeros();
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
