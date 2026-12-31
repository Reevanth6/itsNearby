using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Json;
using ItsNearby.Modules.Analytics;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ItsNearby.ApiTests;

/// <summary>The API with ears: the lines it wrote about faults, and what it counted.</summary>
internal sealed class ClientErrorHost : IAsyncDisposable, ILoggerProvider
{
    public const string Address = "/v1/events/client-error";
    public const string Release = "0123456789abcdef0123456789abcdef01234567";
    public const string Phone = "Mozilla/5.0 (Linux; Android 10; K) Chrome/143.0.0.0 Mobile Safari/537.36";

    private readonly ApiFactory _factory;
    private readonly WebApplicationFactory<Program> _withLogs;
    private readonly MeterListener _listener = new();
    private readonly ConcurrentQueue<(LogLevel Level, string Message)> _lines = new();
    private readonly ConcurrentQueue<(long Value, string Kind, string Surface)> _series = new();
    private readonly ConcurrentQueue<object?> _failedCalls = new();

    public ClientErrorHost(Dictionary<string, string?>? settings = null)
    {
        _factory = new ApiFactory(settings: settings, clientIpAddress: IPAddress.Parse("203.0.113.9"));
        _withLogs = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<ILoggerProvider>(this)));
        Client = _withLogs.CreateClient();
        Client.DefaultRequestHeaders.UserAgent.ParseAdd(Phone);
        // Listened to once the host is up (its meters are its own); its zeros went out before, so again here.
        var meters = _withLogs.Services.GetRequiredService<IMeterFactory>();
        _listener.InstrumentPublished = (instrument, listener) =>
        {
            if (instrument.Name == ClientErrorMetrics.ErrorsTotal
                && ReferenceEquals(instrument.Meter.Scope, meters))
                listener.EnableMeasurementEvents(instrument);
        };
        _listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
            _series.Enqueue((value, (string)tags[0].Value!, (string)tags[1].Value!)));
        _listener.Start();
        _withLogs.Services.GetRequiredService<ClientErrorMetrics>().RecordZeros();
    }

    public HttpClient Client { get; }

    /// <summary>A fault in the web, as a browser reports it.</summary>
    public static object Fault(string route = "/provider", string symbol = "offers") =>
        new { kind = "script", name = "TypeError", route, release = Release, symbol };

    public KnownCalls Calls => _withLogs.Services.GetRequiredService<KnownCalls>();

    /// <summary>The lines' <c>FailedCallId</c>, as the logger was given it.</summary>
    public IReadOnlyCollection<object?> FailedCalls => _failedCalls;

    public IReadOnlyCollection<(long Value, string Kind, string Surface)> Series => _series;

    public HttpMessageHandler ServerHandler() => _withLogs.Server.CreateHandler();

    public Task<HttpResponseMessage> SendAsync(object report) => SendAsync(JsonContent.Create(report));

    public Task<HttpResponseMessage> SendAsync(HttpContent content) => Client.PostAsync(Address, content);

    public List<string> Lines(LogLevel level) =>
        _lines.Where(line => line.Level == level).Select(line => line.Message).ToList();

    public long Counted(string kind, string surface) =>
        _series.Where(series => series.Kind == kind && series.Surface == surface).Sum(series => series.Value);

    public ILogger CreateLogger(string categoryName) =>
        categoryName == typeof(ClientErrorRequest).FullName ? new LineLogger(_lines, _failedCalls) : Quiet.Instance;

    public void Dispose()
    {
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _withLogs.DisposeAsync();
        await _factory.DisposeAsync();
        _listener.Dispose();
    }

    private sealed class LineLogger(ConcurrentQueue<(LogLevel, string)> lines,
        ConcurrentQueue<object?> failedCalls) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            lines.Enqueue((logLevel, formatter(state, exception)));
            if (state is IEnumerable<KeyValuePair<string, object?>> values)
                foreach (var value in values.Where(value => value.Key == "FailedCallId"))
                    failedCalls.Enqueue(value.Value);
        }
    }

    private sealed class Quiet : ILogger
    {
        public static readonly Quiet Instance = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => false;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
        }
    }
}
