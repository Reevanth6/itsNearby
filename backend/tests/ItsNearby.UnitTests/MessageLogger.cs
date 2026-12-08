using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace ItsNearby.UnitTests;

/// <summary>Keeps every message logged, for tests that check what a failure logs.</summary>
internal sealed class MessageLogger<T> : ILogger<T>
{
    private readonly ConcurrentQueue<string> messages = new();

    public List<string> Messages => [.. messages];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter) => messages.Enqueue(formatter(state, exception));
}
