using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace ItsNearby.UnitTests;

/// <summary>Keeps every message logged, for tests that check what a failure logs.</summary>
internal sealed class MessageLogger<T> : ILogger<T>
{
    private readonly ConcurrentQueue<LoggedEntry> entries = new();

    public List<string> Messages => [.. entries.Select(entry => entry.Message)];

    /// <summary>Each message with its level, and whether it carried the exception (a stack trace in the log).</summary>
    public List<LoggedEntry> Entries => [.. entries];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter) =>
        entries.Enqueue(new LoggedEntry(logLevel, formatter(state, exception), exception is not null));
}

internal sealed record LoggedEntry(LogLevel Level, string Message, bool HasException);
