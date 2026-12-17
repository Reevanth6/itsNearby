using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.UnitTests;

/// <summary>A measurement as a test reads it: the instrument, the value and the labels.</summary>
internal sealed record RecordedMeasurement(string Instrument, double Value, IReadOnlyDictionary<string, object?> Tags)
{
    public bool HasTags(params (string Key, string Value)[] tags) =>
        tags.All(tag => Tags.TryGetValue(tag.Key, out var value) && Equals(value, tag.Value));
}

/// <summary>
/// ST-082 slice 2: reads instruments through a <see cref="MeterListener"/>, only those made by one
/// <see cref="IMeterFactory"/> (its own, or a test host's), so a test sees its own measurements while others run; or,
/// for a meter made without a factory (<c>external_calls_total</c>), every instrument of that meter, so the test must
/// filter by labels only it uses.
/// </summary>
internal sealed class MetricCapture : IDisposable
{
    private readonly ServiceProvider _services = new ServiceCollection().AddMetrics().BuildServiceProvider();
    private readonly MeterListener _listener = new();
    private readonly ConcurrentQueue<RecordedMeasurement> _recorded = new();

    public MetricCapture(IMeterFactory? hostFactory = null) : this(hostFactory, meterName: null)
    {
    }

    private MetricCapture(IMeterFactory? hostFactory, string? meterName)
    {
        Factory = hostFactory ?? _services.GetRequiredService<IMeterFactory>();
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            var isCaptured = meterName is null
                ? ReferenceEquals(instrument.Meter.Scope, Factory)
                : instrument.Meter.Name == meterName && instrument.Meter.Scope is null;
            if (isCaptured) listener.EnableMeasurementEvents(instrument);
        };
        _listener.SetMeasurementEventCallback<long>((instrument, value, tags, _) => Add(instrument, value, tags));
        _listener.SetMeasurementEventCallback<int>((instrument, value, tags, _) => Add(instrument, value, tags));
        _listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) => Add(instrument, value, tags));
        _listener.Start();
    }

    public IMeterFactory Factory { get; }

    /// <summary>Every instrument of a meter made without a factory.</summary>
    public static MetricCapture ForStaticMeter(string meterName) => new(hostFactory: null, meterName);

    /// <summary>What a counter added since the capture started, for the labels given.</summary>
    public double Sum(string instrument, params (string Key, string Value)[] tags) =>
        _recorded.Where(measurement => measurement.Instrument == instrument && measurement.HasTags(tags))
            .Sum(measurement => measurement.Value);

    /// <summary>Every measurement of a counter, zeros included, in order.</summary>
    public IReadOnlyList<RecordedMeasurement> All(string instrument) =>
        _recorded.Where(measurement => measurement.Instrument == instrument).ToList();

    /// <summary>Reads the observable instruments now and returns what <paramref name="instrument"/> reported.</summary>
    public IReadOnlyList<RecordedMeasurement> Observe(string instrument)
    {
        var before = _recorded.Count;
        _listener.RecordObservableInstruments();
        return _recorded.Skip(before).Where(measurement => measurement.Instrument == instrument).ToList();
    }

    public void Dispose()
    {
        _listener.Dispose();
        _services.Dispose();
    }

    private void Add<T>(Instrument instrument, T value, ReadOnlySpan<KeyValuePair<string, object?>> tags)
        where T : struct
    {
        var labels = new Dictionary<string, object?>();
        foreach (var tag in tags) labels[tag.Key] = tag.Value;
        _recorded.Enqueue(new RecordedMeasurement(instrument.Name, Convert.ToDouble(value), labels));
    }
}

/// <summary>A meter factory for tests that make instruments without reading them.</summary>
internal static class TestMeters
{
    public static readonly IMeterFactory Factory =
        new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>();
}
