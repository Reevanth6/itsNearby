using System.Collections.Concurrent;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-088 (design §3; security review S-4): a report's log line doesn't say whose browser it was, even when a token comes
/// with it. Every other endpoint's lines do, hashed (ARC-09.1, ST-082).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ClientErrorScopeTests(PostgresFixture database)
{
    [Fact]
    public async Task A_report_sent_with_a_token_is_logged_without_its_user()
    {
        var logs = new ScopeProvider();
        await using var host = new AuthTestHost(database,
            new TestHostOverrides(Services: services => services.AddSingleton<ILoggerProvider>(logs)));
        var token = AuthTestHost.AccessTokenOf(await host.SignInAsync(AuthTestHost.NewPhone()));

        logs.Clear();
        await host.SendSignedInAsync(HttpMethod.Get, "/v1/me", token);
        var isUserOnOtherLines = logs.HasUser;
        logs.Clear();
        var reported = await host.SendSignedInAsync(HttpMethod.Post, "/v1/events/client-error", token,
            new { kind = "script", name = "TypeError", release = "local" });

        Assert.Equal(HttpStatusCode.Accepted, reported.StatusCode);
        Assert.True(isUserOnOtherLines); // so this test would see one
        Assert.False(logs.HasUser);
    }

    /// <summary>Remembers whether a <c>userId</c> scope was opened.</summary>
    private sealed class ScopeProvider : ILoggerProvider, ILogger
    {
        private readonly ConcurrentQueue<string> _keys = new();

        public bool HasUser => _keys.Contains("userId");

        public void Clear() => _keys.Clear();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            if (state is IEnumerable<KeyValuePair<string, object>> values)
                foreach (var (key, _) in values) _keys.Enqueue(key);
            return null;
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
        }

        public void Dispose()
        {
        }
    }
}
