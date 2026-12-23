using System.Diagnostics.Metrics;
using System.Net;
using ItsNearby.SharedKernel;

namespace ItsNearby.Adapters.Resilience;

/// <summary>
/// How an adapter calls out (ARC-06): a deadline per attempt, retries for a transient failure, and a circuit that
/// opens after <see cref="FailuresToOpen"/> failures in a row and stays open for <see cref="OpenFor"/>.
/// </summary>
public sealed record ExternalCallOptions(TimeSpan AttemptTimeout, int Retries, int FailuresToOpen, TimeSpan OpenFor);

/// <summary>The outcomes <c>external_calls_total</c> counts.</summary>
public static class ExternalCallOutcomes
{
    public const string Success = "success";
    public const string Failure = "failure";
    public const string Timeout = "timeout";
    public const string Rejected = "rejected";
}

/// <summary>The <c>external_calls_total</c> counter (ARC-06), tagged with the adapter and the outcome.</summary>
public static class ExternalCallMetrics
{
    public const string MeterName = "ItsNearby.Adapters";
    public const string CounterName = "external_calls_total";

    private static readonly Meter Meter = new(MeterName);

    private static readonly Counter<long> Calls =
        Meter.CreateCounter<long>(CounterName, description: "Calls to external services, by adapter and outcome.");

    public static void Record(string adapter, string outcome) =>
        Calls.Add(1, new KeyValuePair<string, object?>("adapter", adapter),
            new KeyValuePair<string, object?>("outcome", outcome));

    /// <summary>
    /// Counts one call made outside <see cref="ExternalCall"/>, by an adapter with its own deadline and retries
    /// (storage, the malware scanner, the IP database download; ST-082): success when it returns, or when it throws
    /// what <paramref name="isAnswer"/> says is the dependency's answer (a 404); timeout when its own deadline
    /// cancelled it; failure otherwise. The caller's own cancellation is not the dependency's failure and isn't
    /// counted.
    /// </summary>
    public static async Task<T> MeasureAsync<T>(string adapter, Func<Task<T>> call, CancellationToken ct,
        Func<Exception, bool>? isAnswer = null)
    {
        try
        {
            var result = await call();
            Record(adapter, ExternalCallOutcomes.Success);
            return result;
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            Record(adapter, OutcomeOf(exception, isAnswer));
            throw;
        }
    }

    private static string OutcomeOf(Exception exception, Func<Exception, bool>? isAnswer) => exception switch
    {
        _ when isAnswer?.Invoke(exception) == true => ExternalCallOutcomes.Success,
        OperationCanceledException or TimeoutException => ExternalCallOutcomes.Timeout,
        _ => ExternalCallOutcomes.Failure
    };
}

/// <summary>
/// What may be logged about a vendor's failure (ST-082 §11, security review S-3): the exception's type and the HTTP
/// status, never the vendor's text or our request's URL, which can quote a phone number, an address or a key.
/// </summary>
public static class VendorFailures
{
    public static string Describe(Exception exception) => exception switch
    {
        HttpRequestException { StatusCode: { } status } => $"{nameof(HttpRequestException)} {(int)status}",
        _ => exception.GetType().Name
    };
}

/// <summary>Thrown without calling out while the adapter's circuit is open.</summary>
public sealed class ExternalCallRejectedException(string adapter)
    : Exception($"The {adapter} circuit is open, so the call was not made.");

/// <summary>
/// Counts transient failures in a row and refuses calls while open. Half open, all calls admitted: when the open
/// period ends every call goes through, not a single probe, and one more failure opens it again at once; a success
/// closes it. Each process has its own (CS-46): API replicas may briefly disagree about a dependency, which costs at
/// most a few calls.
/// </summary>
public sealed class CircuitBreaker(int failuresToOpen, TimeSpan openFor, IClock clock)
{
    private readonly Lock gate = new();
    private int failuresInARow;
    private DateTimeOffset? openUntil;

    public bool AllowsCall()
    {
        lock (gate)
        {
            if (openUntil is not { } until) return true;
            if (clock.UtcNow < until) return false;
            openUntil = null;
            failuresInARow = failuresToOpen - 1;
            return true;
        }
    }

    /// <summary>
    /// Whether a call would be refused now. Changes nothing, unlike <see cref="AllowsCall"/>, so a caller may ask
    /// before it does work that a refused call would waste.
    /// </summary>
    public bool IsOpen()
    {
        lock (gate) return clock.UtcNow < openUntil;
    }

    public void RecordSuccess()
    {
        lock (gate)
        {
            failuresInARow = 0;
            openUntil = null;
        }
    }

    public void RecordFailure()
    {
        lock (gate)
        {
            failuresInARow++;
            if (failuresInARow >= failuresToOpen) openUntil = clock.UtcNow + openFor;
        }
    }
}

/// <summary>
/// Runs one adapter's calls under its <see cref="ExternalCallOptions"/> and records each attempt in
/// <c>external_calls_total</c>. A caller's own cancellation is never retried or counted as the dependency's failure.
/// One instance per adapter, held by the adapter's singleton, so its circuit covers every call the process makes.
/// </summary>
public sealed class ExternalCall(string adapter, ExternalCallOptions options, IClock clock)
{
    private readonly CircuitBreaker breaker = new(options.FailuresToOpen, options.OpenFor, clock);

    /// <summary>
    /// True, counted as a rejected call, while the circuit is open: the caller gives up before it starts its own work.
    /// </summary>
    public bool RefusesNow()
    {
        if (!breaker.IsOpen()) return false;
        ExternalCallMetrics.Record(adapter, ExternalCallOutcomes.Rejected);
        return true;
    }

    public async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> call, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            if (!breaker.AllowsCall())
            {
                ExternalCallMetrics.Record(adapter, ExternalCallOutcomes.Rejected);
                throw new ExternalCallRejectedException(adapter);
            }
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(options.AttemptTimeout);
            try
            {
                var result = await call(deadline.Token);
                breaker.RecordSuccess();
                ExternalCallMetrics.Record(adapter, ExternalCallOutcomes.Success);
                return result;
            }
            catch (Exception exception) when (!ct.IsCancellationRequested)
            {
                var isTimeout = exception is OperationCanceledException;
                var isTransient = IsTransient(exception);
                // A 4xx or a bad body is about this request, not the dependency's health, so only transient failures
                // count toward the circuit: bad input from one caller must not shut the adapter for everyone.
                if (isTransient) breaker.RecordFailure();
                ExternalCallMetrics.Record(adapter,
                    isTimeout ? ExternalCallOutcomes.Timeout : ExternalCallOutcomes.Failure);
                if (attempt < options.Retries && isTransient) continue;
                if (isTimeout)
                    throw new TimeoutException($"{adapter} gave no answer within {options.AttemptTimeout}.", exception);
                throw;
            }
        }
    }

    /// <summary>Worth one more try: a timeout, a lost connection, a 5xx or a 429. A 4xx or a bad body is not.</summary>
    public static bool IsTransient(Exception exception) => exception switch
    {
        OperationCanceledException => true,
        HttpRequestException { StatusCode: null } => true,
        HttpRequestException { StatusCode: { } status } =>
            (int)status >= 500 || status == HttpStatusCode.TooManyRequests,
        _ => false
    };
}
