namespace ItsNearby.UnitTests;

/// <summary>
/// The collection of the test classes that start a trace listener. A listener hears every span of the process, and
/// <c>ExceptionEventRedaction</c> writes an exception event's tags once for each one alive, so two such classes
/// running at once gave an event its tags twice, or counted one class's spans in the other's (CI, 2026-12-26).
/// Being members of one collection is what keeps them apart: xUnit runs a collection's classes one after another.
/// A new test class that starts a listener, or builds a host with telemetry, joins it.
/// </summary>
[CollectionDefinition(Name)]
public sealed class TraceListenerTests
{
    public const string Name = "Trace listeners";
}
