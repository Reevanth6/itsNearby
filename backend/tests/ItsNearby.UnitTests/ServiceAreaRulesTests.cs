using System.Text.Json;
using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-051 slice 3: API-40.8's request checks (01 §4.4, DB-02.2, DEC-046; design §15.2; security review ST-051 S-4),
/// the GeoJSON shape checks, and the "ServiceAreas" limits.
/// </summary>
public sealed class ServiceAreaRulesTests
{
    private static readonly ServiceAreaOptions Options = new();
    private static readonly Guid Koramangala = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Indiranagar = Guid.Parse("00000000-0000-0000-0000-0000000000a2");

    private const string Square = """
        {"type":"Polygon","coordinates":[[[77.62,12.93],[77.65,12.93],[77.65,12.96],[77.62,12.96],[77.62,12.93]]]}
        """;

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static ServiceAreaInput Radius(double? km) => new() { Kind = ServiceAreaKinds.Radius, RadiusKm = km };

    private static ServiceAreaInput Localities(params Guid[] ids) =>
        new() { Kind = ServiceAreaKinds.Localities, LocalityIds = ids };

    private static ServiceAreaInput Polygon(string json = Square) =>
        new() { Kind = ServiceAreaKinds.Polygon, Polygon = Json(json) };

    private static Result<IReadOnlyList<PlannedArea>> Check(string locationType, params ServiceAreaInput?[] areas) =>
        ServiceAreaRules.Check(new SetServiceAreasRequest(areas), locationType, Options);

    private static string MessageOf(Result<IReadOnlyList<PlannedArea>> result)
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorCodes.ValidationFailed, result.Error.Code);
        return result.Error.Message;
    }

    [Fact]
    public void One_area_of_each_kind_is_planned_in_the_order_sent()
    {
        var planned = Check(LocationTypes.Hybrid, Polygon(), Radius(5), Localities(Koramangala, Indiranagar));

        Assert.True(planned.IsSuccess);
        Assert.Equal([ServiceAreaKinds.Polygon, ServiceAreaKinds.Radius, ServiceAreaKinds.Localities],
            planned.Value.Select(area => area.Kind));
        Assert.Equal(5000, Assert.IsType<PlannedRadius>(planned.Value[1]).RadiusMetres);
        Assert.Equal([Koramangala, Indiranagar], Assert.IsType<PlannedLocalities>(planned.Value[2]).LocalityIds);
    }

    [Fact]
    public void A_storefront_has_no_service_areas()
    {
        Assert.Contains("storefront", MessageOf(Check(LocationTypes.Storefront, Radius(5))));
    }

    [Fact]
    public void The_set_holds_one_to_three_areas_and_no_empty_one()
    {
        Assert.Contains("1 to 3", MessageOf(Check(LocationTypes.Hybrid)));
        Assert.Contains("1 to 3", MessageOf(Check(LocationTypes.Hybrid, Radius(5), null)));
        Assert.Contains("1 to 3", MessageOf(ServiceAreaRules.Check(new SetServiceAreasRequest(null),
            LocationTypes.Hybrid, Options)));
        Assert.Contains("1 to 3", MessageOf(Check(LocationTypes.Hybrid, Radius(5), Localities(Koramangala),
            Polygon(), Radius(6))));
    }

    [Fact]
    public void Two_areas_of_one_kind_are_refused()
    {
        Assert.Contains("one area of each kind", MessageOf(Check(LocationTypes.Hybrid, Radius(5), Radius(6))));
    }

    [Fact]
    public void A_centre_sent_by_the_client_is_refused_not_ignored()
    {
        // Security review ST-051 S-4: the server places a radius's centre.
        var area = Radius(5) with { OtherFields = new() { ["center"] = Json("""{"lat":12.9,"lon":77.6}""") } };

        Assert.Contains("center", MessageOf(Check(LocationTypes.Hybrid, area)));
    }

    [Fact]
    public void An_area_sends_only_its_own_field()
    {
        Assert.Contains("own field", MessageOf(Check(LocationTypes.Hybrid, Radius(5) with { LocalityIds = [] })));
        Assert.Contains("own field", MessageOf(Check(LocationTypes.Hybrid, Radius(5) with { Polygon = Json("{}") })));
        Assert.Contains("own field", MessageOf(Check(LocationTypes.Hybrid, Localities(Koramangala) with
        {
            RadiusKm = 5
        })));
        Assert.Contains("own field", MessageOf(Check(LocationTypes.Hybrid, Localities(Koramangala) with
        {
            Polygon = Json(Square)
        })));
        Assert.Contains("own field", MessageOf(Check(LocationTypes.Hybrid, Polygon() with { RadiusKm = 5 })));
        Assert.Contains("own field", MessageOf(Check(LocationTypes.Hybrid, Polygon() with { LocalityIds = [] })));
    }

    [Theory]
    [InlineData("CIRCLE")]
    [InlineData(null)]
    public void An_unknown_kind_is_refused(string? kind)
    {
        Assert.Contains("RADIUS, LOCALITIES or POLYGON",
            MessageOf(Check(LocationTypes.Hybrid, new ServiceAreaInput { Kind = kind })));
    }

    [Theory]
    [InlineData(LocationTypes.Hybrid, 1, true)]
    [InlineData(LocationTypes.Hybrid, 0.9, false)]
    [InlineData(LocationTypes.ServiceAreaOnly, 2, true)]
    [InlineData(LocationTypes.ServiceAreaOnly, 1.9, false)]
    [InlineData(LocationTypes.ServiceAreaOnly, 25, true)]
    [InlineData(LocationTypes.Hybrid, 25.1, false)]
    public void A_radius_is_1_to_25_km_or_2_to_25_for_a_service_area_provider(string locationType, double km,
        bool isAllowed)
    {
        // 01 §4.4, DB-02.2.
        Assert.Equal(isAllowed, Check(locationType, Radius(km)).IsSuccess);
    }

    [Fact]
    public void A_radius_needs_its_distance()
    {
        Assert.Contains("radiusKm must be from 2 to 25", MessageOf(Check(LocationTypes.ServiceAreaOnly, Radius(null))));
    }

    [Fact]
    public void Localities_are_1_to_30_and_distinct()
    {
        var thirty = Enumerable.Range(0, 30).Select(_ => Guid.NewGuid()).ToArray();

        Assert.True(Check(LocationTypes.Hybrid, Localities(thirty)).IsSuccess);
        Assert.Contains("1 to 30", MessageOf(Check(LocationTypes.Hybrid, Localities([.. thirty, Guid.NewGuid()]))));
        Assert.Contains("1 to 30", MessageOf(Check(LocationTypes.Hybrid, Localities())));
        Assert.Contains("1 to 30", MessageOf(Check(LocationTypes.Hybrid,
            new ServiceAreaInput { Kind = ServiceAreaKinds.Localities })));
        Assert.Contains("twice", MessageOf(Check(LocationTypes.Hybrid, Localities(Koramangala, Koramangala))));
    }

    [Fact]
    public void A_polygon_area_needs_its_polygon_of_a_checked_shape()
    {
        Assert.Contains("needs polygon", MessageOf(Check(LocationTypes.Hybrid,
            new ServiceAreaInput { Kind = ServiceAreaKinds.Polygon })));
        Assert.Contains("Polygon or MultiPolygon", MessageOf(Check(LocationTypes.Hybrid,
            Polygon("""{"type":"Point","coordinates":[77.6,12.9]}"""))));
    }

    [Fact]
    public void A_polygon_is_rewritten_with_only_its_type_and_coordinates()
    {
        // Nothing else the client sent (a crs, a bbox) reaches the database.
        var canonical = GeoJsonPolygons.Canonical(Json("""
            {"type":"Polygon","crs":{"type":"name"},"bbox":[0,0,1,1],
             "coordinates":[[[77.62,12.93],[77.65,12.93],[77.65,12.96],[77.62,12.93]]]}
            """), 500);

        const string expected =
            """{"type":"Polygon","coordinates":[[[77.62,12.93],[77.65,12.93],[77.65,12.96],[77.62,12.93]]]}""";
        Assert.Equal(expected, canonical.Value);
    }

    [Fact]
    public void A_multipolygon_keeps_each_polygon_and_its_holes()
    {
        const string ring = "[[77.62,12.93],[77.65,12.93],[77.65,12.96],[77.62,12.93]]";
        const string hole = "[[77.63,12.935],[77.64,12.935],[77.64,12.94],[77.63,12.935]]";
        var json = $$"""{"type":"MultiPolygon","coordinates":[[{{ring}},{{hole}}],[{{ring}}]]}""";

        Assert.Equal(json, GeoJsonPolygons.Canonical(Json(json), 500).Value);
    }

    [Theory]
    [InlineData("[]", "GeoJSON object")]
    [InlineData("""{"coordinates":[]}""", "GeoJSON object")]
    [InlineData("""{"type":1,"coordinates":[]}""", "GeoJSON object")]
    [InlineData("""{"type":"Polygon"}""", "GeoJSON object")]
    [InlineData("""{"type":"Polygon","coordinates":{}}""", "GeoJSON object")]
    [InlineData("""{"type":"MultiPolygon","coordinates":[]}""", "holds no polygon")]
    [InlineData("""{"type":"Polygon","coordinates":[]}""", "array of rings")]
    [InlineData("""{"type":"MultiPolygon","coordinates":[1]}""", "array of rings")]
    [InlineData("""{"type":"Polygon","coordinates":[[[77.6,12.9],[77.7,12.9],[77.6,12.9]]]}""", "at least 4")]
    [InlineData("""{"type":"Polygon","coordinates":[1]}""", "at least 4")]
    [InlineData("""{"type":"Polygon","coordinates":[[[77.6,12.9],[77.7,12.9],[77.7,13],[77.6,13.1]]]}""",
        "ends where it starts")]
    [InlineData("""{"type":"Polygon","coordinates":[[[77.6,12.9],[77.7,12.9],[77.7,13],[77.65,12.9]]]}""",
        "ends where it starts")]
    [InlineData("""{"type":"Polygon","coordinates":[[[77.6,12.9],[77.7,12.9],[77.7,13],[77.6]]]}""", "[lon, lat]")]
    [InlineData("""{"type":"Polygon","coordinates":[[[77.6,12.9],[77.7,12.9],[77.7,13],1]]}""", "[lon, lat]")]
    [InlineData("""{"type":"Polygon","coordinates":[[[77.6,12.9],[77.7,12.9],["77.7",13],[77.6,12.9]]]}""",
        "[lon, lat]")]
    [InlineData("""{"type":"Polygon","coordinates":[[[77.6,12.9],[77.7,12.9],[77.7,"13"],[77.6,12.9]]]}""",
        "[lon, lat]")]
    [InlineData("""{"type":"Polygon","coordinates":[[[77.6,12.9],[77.7,12.9],[1e400,13],[77.6,12.9]]]}""",
        "[lon, lat]")]
    [InlineData("""{"type":"Polygon","coordinates":[[[77.6,12.9],[77.7,12.9],[77.7,1e400],[77.6,12.9]]]}""",
        "[lon, lat]")]
    [InlineData("""{"type":"Polygon","coordinates":[[[77.6,12.9],[77.7,12.9],[77.7,91],[77.6,12.9]]]}""", "[lon, lat]")]
    public void A_polygon_of_the_wrong_shape_is_refused(string json, string message)
    {
        var canonical = GeoJsonPolygons.Canonical(Json(json), 500);

        Assert.False(canonical.IsSuccess);
        Assert.Contains(message, canonical.Error.Message);
    }

    [Fact]
    public void A_polygon_stops_at_its_position_limit_counting_every_ring()
    {
        const string ring = "[[77.62,12.93],[77.65,12.93],[77.65,12.96],[77.62,12.93]]";
        var eight = Json($$"""{"type":"Polygon","coordinates":[{{ring}},{{ring}}]}""");

        Assert.True(GeoJsonPolygons.Canonical(eight, 8).IsSuccess);
        Assert.Contains("at most 7 positions", GeoJsonPolygons.Canonical(eight, 7).Error!.Message);
    }

    [Fact]
    public void Without_a_section_the_design_defaults_apply()
    {
        var options = ServiceAreaOptions.From(new ConfigurationBuilder().Build());

        Assert.Equal((1, 2, 25, 30, 500, 500, 12, 32643), (options.MinRadiusKm, options.MinServiceAreaOnlyRadiusKm,
            options.MaxRadiusKm, options.MaxLocalities, options.MaxPolygonPositions, options.SimplifyMetres,
            options.MinServiceAreaOnlyPolygonKm2, options.MetricSrid));
    }

    [Theory]
    [InlineData("MinRadiusKm", "0")]
    [InlineData("MinServiceAreaOnlyRadiusKm", "0.5")]
    [InlineData("MaxRadiusKm", "1.5")]
    [InlineData("MaxLocalities", "0")]
    [InlineData("MaxPolygonPositions", "3")]
    [InlineData("SimplifyMetres", "0")]
    [InlineData("MinServiceAreaOnlyPolygonKm2", "0")]
    [InlineData("MetricSrid", "0")]
    public void An_unusable_limit_stops_the_start(string key, string value)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            [new KeyValuePair<string, string?>($"{ServiceAreaOptions.Section}:{key}", value)]).Build();

        Assert.Throws<InvalidOperationException>(() => ServiceAreaOptions.From(configuration));
    }
}
