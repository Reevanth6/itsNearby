using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace ItsNearby.IntegrationTests;

internal sealed record LogEntry(LogLevel Level, string Message, Exception? Exception);

/// <summary>Keeps what is logged through it, so a test can check the entries.</summary>
internal sealed class RecordingLogger : ILogger
{
    private readonly ConcurrentQueue<LogEntry> _entries = new();

    public IReadOnlyCollection<LogEntry> Entries => _entries;

    public ILogger<T> For<T>() => new TypedLogger<T>(this);

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter) =>
        _entries.Enqueue(new LogEntry(logLevel, formatter(state, exception), exception));

    private sealed class TypedLogger<T>(RecordingLogger recorder) : ILogger<T>
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            recorder.Log(logLevel, eventId, state, exception, formatter);
    }
}

/// <summary>Gives a whole host's log lines to one <see cref="RecordingLogger"/>.</summary>
internal sealed class RecordingProvider(RecordingLogger logs) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => logs;

    public void Dispose()
    {
    }
}
