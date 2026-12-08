namespace ItsNearby.Infrastructure;

/// <summary>
/// Something the API must have before it takes traffic (ARC-09.3): <c>/health/ready</c> answers 503 until every
/// registered check is ready, so the load balancer routes elsewhere meanwhile. A check never goes back to not ready
/// for something the API can still serve without.
/// </summary>
public interface IReadinessCheck
{
    /// <summary>Shown in the 503 body: what the API is still waiting for.</summary>
    string Name { get; }

    bool IsReady { get; }
}
