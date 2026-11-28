using ItsNearby.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.UnitTests;

public sealed class SharedKernelTests
{
    [Fact]
    public void Ids_are_uuid_v7_and_time_ordered()
    {
        // ADR-02, DB-00.1: time-ordered ids for index locality.
        var idGenerator = new UuidV7Generator();

        var firstId = idGenerator.NewId();
        Thread.Sleep(2);
        var secondId = idGenerator.NewId();

        Assert.Equal(7, firstId.Version);
        Assert.True(string.CompareOrdinal(firstId.ToString(), secondId.ToString()) < 0);
    }

    [Fact]
    public void System_clock_returns_current_utc_time()
    {
        var before = DateTimeOffset.UtcNow;

        var now = new SystemClock().UtcNow;

        Assert.InRange(now, before, DateTimeOffset.UtcNow);
        Assert.Equal(TimeSpan.Zero, now.Offset);
    }

    [Fact]
    public void Radius_ladder_is_5_10_20_50_km() =>
        // D003, LOC-03.1
        Assert.Equal(new[] { 5, 10, 20, 50 }, SearchRadius.LadderKm);

    [Theory]
    [InlineData(12.9716, 77.5946, true)]   // MG Road
    [InlineData(19.0760, 72.8777, false)]  // Mumbai
    [InlineData(12.9716, 76.0000, false)]  // inside latitude band, west of the city
    [InlineData(12.6000, 77.5946, false)]  // south of the city
    public void Bengaluru_box_contains_only_city_points(double latitude, double longitude, bool isInside) =>
        Assert.Equal(isInside, new GeoPoint(latitude, longitude).IsInBengaluruBox);

    [Fact]
    public void Successful_result_carries_value_and_no_error()
    {
        var result = Result<int>.Ok(42);

        Assert.True(result.IsSuccess);
        Assert.Equal(42, result.Value);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Failed_result_carries_error_and_no_value()
    {
        var notFound = new Error(ErrorCodes.NotFound, "Branch not found.", 404);

        var result = Result<string>.Fail(notFound);

        Assert.False(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal(notFound, result.Error);
    }

    [Fact]
    public void Page_keeps_items_and_next_cursor()
    {
        // API-01.4 cursor envelope
        var page = new Page<string>(["a", "b"], "cursor-2");

        Assert.Equal(["a", "b"], page.Items);
        Assert.Equal("cursor-2", page.NextCursor);
    }

    [Fact]
    public void Integration_event_envelope_keeps_every_field()
    {
        // ARC-04.2 outbox envelope
        var eventId = Guid.CreateVersion7();
        var aggregateId = Guid.CreateVersion7();
        var correlationId = Guid.CreateVersion7();
        var occurredAt = DateTimeOffset.UtcNow;

        var integrationEvent = new IntegrationEvent(eventId, "OfferPublished", 1, "Offer", aggregateId,
            occurredAt, correlationId, CausationId: null, ActorUserId: null, PayloadJson: "{}");

        Assert.Equal(eventId, integrationEvent.Id);
        Assert.Equal("OfferPublished", integrationEvent.Type);
        Assert.Equal(1, integrationEvent.Version);
        Assert.Equal("Offer", integrationEvent.AggregateType);
        Assert.Equal(aggregateId, integrationEvent.AggregateId);
        Assert.Equal(occurredAt, integrationEvent.OccurredAt);
        Assert.Equal(correlationId, integrationEvent.CorrelationId);
        Assert.Null(integrationEvent.CausationId);
        Assert.Null(integrationEvent.ActorUserId);
        Assert.Equal("{}", integrationEvent.PayloadJson);
    }
}
