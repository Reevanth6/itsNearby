using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace ItsNearby.ApiTests;

/// <summary>
/// Disposes the rate limiters of a test host's request pipeline with the host's services (BUG-018; CS-40).
/// <para>
/// Nothing in ASP.NET Core disposes them: not the middleware's own limiter for endpoint policies, nor the
/// <c>GlobalLimiter</c> the API gives it (Host.Api's <c>Program.cs</c>). In production that is harmless, as a process
/// has one host. A limiter that isn't disposed keeps its timer running, and the timer keeps the middleware, the
/// pipeline behind it and so the whole host. A test process starts a host for almost every test.
/// </para>
/// <para>
/// The middleware gives no way to its limiters, so this remembers the pipeline as it is built and, at the end, looks
/// through its middleware for them. <c>ApiHostReleaseTests</c> (here and in ItsNearby.IntegrationTests, where this
/// file is linked) fail when a disposed host stays in memory, for this or any other reason.
/// </para>
/// </summary>
internal sealed class RateLimiterDisposal : IStartupFilter, IAsyncDisposable
{
    private const BindingFlags OwnInstanceFields =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    private RequestDelegate? _pipeline;

    /// <summary>Adds nothing to the pipeline: the step hands back what follows it, and keeps a reference.</summary>
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(rest => _pipeline = rest);
        next(app);
    };

    /// <summary>Runs when the host's services are disposed, which is after the host has stopped.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_pipeline is null)
            return; // The host never started.
        var limiters = LimitersIn(_pipeline);
        // The API always uses rate limiting, so none found means ASP.NET Core now keeps its limiters elsewhere.
        if (limiters.Count == 0)
            throw new InvalidOperationException(
                "BUG-018: no rate limiter was found in the test host's pipeline, so none was disposed. "
                + "Check where this ASP.NET Core version's RateLimitingMiddleware keeps its limiters.");
        foreach (var limiter in limiters)
            await limiter.DisposeAsync();
    }

    /// <summary>
    /// Every rate limiter a middleware of the pipeline holds in a field. The search goes from each delegate to the
    /// object it calls, and from that object to the delegates in its fields (its <c>next</c>). A closure can hold the
    /// middleware itself (one whose <c>Invoke</c> takes services), so all of a closure's fields are followed.
    /// </summary>
    private static HashSet<PartitionedRateLimiter<HttpContext>> LimitersIn(RequestDelegate pipeline)
    {
        var limiters = new HashSet<PartitionedRateLimiter<HttpContext>>(ReferenceEqualityComparer.Instance);
        var visited = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<object>([pipeline]);
        while (pending.TryPop(out var current))
        {
            if (!visited.Add(current))
                continue;
            var isEveryValueFollowed = current is Delegate || IsClosure(current.GetType());
            foreach (var value in ValuesHeldBy(current))
            {
                if (value is PartitionedRateLimiter<HttpContext> limiter)
                    limiters.Add(limiter);
                else if (isEveryValueFollowed || value is Delegate)
                    pending.Push(value);
            }
        }
        return limiters;
    }

    private static bool IsClosure(Type type) => type.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false);

    /// <summary>What a delegate calls, or what an object's fields refer to (its base classes' fields too).</summary>
    private static IEnumerable<object> ValuesHeldBy(object holder)
    {
        if (holder is Delegate calls)
            return calls.GetInvocationList().Select(call => call.Target).OfType<object>();
        return TypeAndBaseTypesOf(holder.GetType())
            .SelectMany(type => type.GetFields(OwnInstanceFields))
            .Where(field => !field.FieldType.IsValueType && !field.FieldType.IsPointer)
            .Select(field => field.GetValue(holder))
            .OfType<object>();
    }

    private static IEnumerable<Type> TypeAndBaseTypesOf(Type type)
    {
        for (var current = type; current is not null; current = current.BaseType)
            yield return current;
    }
}
