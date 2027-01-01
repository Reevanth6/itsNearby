using ItsNearby.Modules.Provider;
using static ItsNearby.UnitTests.StarterTestKit;

namespace ItsNearby.UnitTests;

/// <summary>ST-083 design §9.3 and §9.4, rules 8 and 9: what a read does with each place it meets or misses.</summary>
public sealed class StarterPlannerTests
{
    private const double Metre = 1 / 111_320.0;

    private static readonly Guid Koramangala = Guid.Parse("00000000-0000-0000-0000-0000000000a3");
    private static readonly Guid Chickpet = Guid.Parse("00000000-0000-0000-0000-0000000000a4");

    [Fact]
    public void A_new_place_is_added_with_its_locality()
    {
        var step = PlanOne(Listing());

        Assert.Equal((StarterAction.Add, Koramangala), (step.Action, step.LocalityId));
        Assert.Equal("Asha Bakery", step.Listing!.Name);
    }

    [Fact]
    public void A_place_that_shows_the_same_is_kept_and_one_that_shows_something_new_changes()
    {
        var was = Listing(street: "80 Feet Road", nameKn: "ಆಶಾ");
        var row = Standing(was);

        Assert.Equal(StarterAction.Keep, PlanOne(was, row).Action);
        foreach (var now in new[]
                 {
                     was with { Name = "Asha Bakers" }, was with { NameKn = null }, was with { Street = null },
                     was with { CategoryId = CategoryId("cafes") }, was with { Lat = Lat + 0.0001 },
                     was with { Lon = Lon + 0.0001 }
                 })
            Assert.Equal((StarterAction.Change, now), (PlanOne(now, row).Action, PlanOne(now, row).Listing));
        Assert.Equal(StarterAction.Change, PlanOne(was, Standing(was, locality: Chickpet)).Action);
    }

    [Fact]
    public void What_staff_corrected_stays_and_the_rest_follows_the_map()
    {
        var was = Listing("Asha Cakes", nameKn: "ಆಶಾ", street: "MG Road", category: "cafes");
        var map = Listing("Aasha Bakery", Lat + 0.0001, Lon + 0.0001, street: "80 Feet Road");
        string[] everything = [StarterFields.Name, StarterFields.Category, StarterFields.Street, StarterFields.Point];

        var all = PlanOne(map, Standing(was, corrected: everything, locality: Chickpet));
        var name = PlanOne(map, Standing(was, corrected: [StarterFields.Name])).Listing!;

        Assert.Equal((StarterAction.Keep, Chickpet), (all.Action, all.LocalityId));
        Assert.Equal(("Asha Cakes", "ಆಶಾ", map.Street, map.CategoryId, map.Lat, map.Lon),
            (name.Name, name.NameKn, name.Street, name.CategoryId, name.Lat, name.Lon));
        // Both names say who the shop is, for finding doubles.
        Assert.Equal(["aashabakery", "ashacakes", "ಆಶಾ"], name.NameKeys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void A_listing_that_staff_decide_about_shows_what_it_showed()
    {
        var was = Listing();
        var row = Standing(was, isWithStaff: true, locality: Chickpet);

        var step = PlanOne(Listing("Usha Bakers", Lat + 0.0001, category: "cafes"), row);

        Assert.Equal((StarterAction.Keep, was, Chickpet), (step.Action, step.Listing, step.LocalityId));
    }

    [Fact]
    public void A_category_that_staff_chose_still_has_to_be_open()
    {
        var row = Standing(Listing(category: "cafes"), corrected: [StarterFields.Category]);

        foreach (var catalog in new[] { Catalog(closed: ["cafes"]), Catalog(hidden: ["cafes"]) })
        {
            var step = Assert.Single(StarterPlanner.Plan(
                Input([Taken(1, Listing())], row) with { Catalog = catalog }));

            Assert.Equal((StarterAction.End, StarterRules.ClosedCategory), (step.Action, step.Rule));
        }
    }

    [Fact]
    public void A_rule_leaves_a_new_place_out_ends_a_listing_and_asks_staff_while_somebody_claims_it()
    {
        Assert.Equal((StarterAction.LeaveOut, StarterRules.BarredWord), StepOfBarred());
        Assert.Equal((StarterAction.LeaveOut, StarterRules.BarredWord), StepOfBarred(Gone()));
        Assert.Equal((StarterAction.End, StarterRules.BarredWord), StepOfBarred(Standing(Listing())));
        Assert.Equal((StarterAction.AskStaff, StarterRules.BarredWord),
            StepOfBarred(Standing(Listing(), isWithStaff: true)));
        Assert.Equal((StarterAction.LeaveAlone, null), StepOfBarred(Standing(Listing(), isClaimed: true)));
    }

    [Fact]
    public void A_place_outside_our_region_stays_out()
    {
        var step = Assert.Single(StarterPlanner.Plan(
            Input([Taken(1, Listing())]) with { LocalityByPlace = new Dictionary<MapPlaceId, Guid>() }));

        Assert.Equal((StarterAction.LeaveOut, StarterRules.OutsideRegion), (step.Action, step.Rule));
    }

    [Fact]
    public void A_place_that_left_the_map_ends_last_and_one_we_never_listed_is_forgotten()
    {
        var steps = StarterPlanner.Plan(Input([Taken(9, Listing("Zeta"))], Standing(Listing(), id: 1),
            Standing(Listing(), id: 2, isWithStaff: true), Standing(Listing(), id: 3, isClaimed: true), Gone(4)));

        Assert.Equal(
            [
                (9, StarterAction.Add, null), (1, StarterAction.End, StarterRules.LeftTheMap),
                (2, StarterAction.AskStaff, StarterRules.LeftTheMap), (3, StarterAction.LeaveAlone, null),
                (4, StarterAction.Forget, null)
            ],
            steps.Select(step => (step.Id.Number, step.Action, step.Rule)));
    }

    [Fact]
    public void A_place_that_had_ended_comes_back_when_the_rules_allow_it() =>
        Assert.Equal(StarterAction.Add, PlanOne(Listing(), Gone()).Action);

    [Fact]
    public void The_second_entry_of_a_shop_is_a_double_within_60_metres()
    {
        var near = Listing("Asha-Bakery.", Lat + (59 * Metre));

        var steps = StarterPlanner.Plan(Input([Taken(1, Listing()), Taken(2, near)]));

        Assert.Equal([(StarterAction.Add, null), (StarterAction.LeaveOut, StarterRules.Double)],
            steps.Select(step => (step.Action, step.Rule)));
        Assert.Equal(StarterAction.Add, SecondBeside(Listing(lat: Lat + (61 * Metre))));
        Assert.Equal(StarterAction.Add, SecondBeside(Listing("Usha Bakery")));
        // A degree from west to east is shorter than one from south to north.
        Assert.Equal(StarterAction.LeaveOut, SecondBeside(Listing(lon: Lon + (61 * Metre))));
    }

    [Fact]
    public void A_listing_people_know_is_never_the_double()
    {
        // The new entry has the smaller id and would be met first.
        var steps = StarterPlanner.Plan(Input([Taken(1, Listing()), Taken(2, Listing())], Standing(Listing(), id: 2)));

        Assert.Equal([(2, StarterAction.Keep), (1, StarterAction.LeaveOut)],
            steps.Select(step => (step.Id.Number, step.Action)));
    }

    [Fact]
    public void A_listing_that_waits_for_staff_still_has_no_double()
    {
        var steps = StarterPlanner.Plan(Input(
            [(Node(1), StarterVerdict.LeftOut(StarterRules.TooOld)), Taken(2, Listing())],
            Standing(Listing(), isWithStaff: true)));

        Assert.Equal([StarterAction.AskStaff, StarterAction.LeaveOut], steps.Select(step => step.Action));
    }

    [Fact]
    public void Nor_when_the_map_draws_the_shop_again_under_a_new_id()
    {
        // The old place has left the map, and its listing is suspended or claimed: a second one beside it would undo
        // what staff decided, or are about to.
        var steps = StarterPlanner.Plan(Input([Taken(2, Listing())], Standing(Listing(), isWithStaff: true)));

        Assert.Equal(
            [
                (2, StarterAction.LeaveOut, StarterRules.Double), (1, StarterAction.AskStaff, StarterRules.LeftTheMap)
            ],
            steps.Select(step => (step.Id.Number, step.Action, step.Rule)));
    }

    [Fact]
    public void A_shop_that_the_map_draws_again_gets_a_listing_in_the_same_read()
    {
        // A point on the map often becomes a building: the old listing ends, and mustn't keep the new one out.
        var steps = StarterPlanner.Plan(Input([Taken(2, Listing())], Standing(Listing())));

        Assert.Equal([(2, StarterAction.Add, null), (1, StarterAction.End, StarterRules.LeftTheMap)],
            steps.Select(step => (step.Id.Number, step.Action, step.Rule)));
    }

    [Fact]
    public void A_shop_that_joined_without_showing_where_it_is_keeps_its_name_out_of_the_whole_city()
    {
        var joined = new StarterDoubles();
        joined.AddAnywhere(["ashabakery"]);

        var steps = StarterPlanner.Plan(
            Input([Taken(1, Listing(lat: Lat + 0.1)), Taken(2, Listing("Usha Bakery"))]) with { Doubles = joined });

        Assert.Equal([(StarterAction.LeaveOut, StarterRules.Double), (StarterAction.Add, null)],
            steps.Select(step => (step.Action, step.Rule)));
    }

    [Fact]
    public void A_shop_that_joined_keeps_its_place_on_the_map_out()
    {
        var joined = new StarterDoubles();
        joined.Add(["ashabakery"], Lat, Lon);

        var step = Assert.Single(StarterPlanner.Plan(Input([Taken(1, Listing())]) with { Doubles = joined }));

        Assert.Equal((StarterAction.LeaveOut, StarterRules.Double), (step.Action, step.Rule));
    }

    [Fact]
    public void A_place_that_staff_removed_stays_forgotten_under_its_id_and_under_a_new_one()
    {
        var removed = new StarterRemovedPlaces([Removal(Node(1), Listing())], Keys(1));

        var newcomers = Input([Taken(1, Listing("Renamed")), Taken(2, Listing()), Taken(3, Listing("Zeta"))], Gone());
        var steps = StarterPlanner.Plan(newcomers with { Removed = removed });
        var listed = Input([Taken(2, Listing())], Standing(Listing(), id: 2));
        var standing = StarterPlanner.Plan(listed with { Removed = removed });

        Assert.Equal([StarterAction.Forget, StarterAction.Forget, StarterAction.Add],
            steps.Select(step => step.Action));
        // Another listing of that name nearby came in before the removal: staff chose which of the two to remove.
        Assert.Equal(StarterAction.Keep, Assert.Single(standing).Action);
    }

    [Fact]
    public void A_listing_that_still_stands_though_its_place_was_removed_ends_or_waits_for_staff()
    {
        // Forgetting the place would leave a listing that no read meets again.
        var removed = new StarterRemovedPlaces([Removal(Node(1), Listing())], Keys(1));

        Assert.Equal((StarterAction.End, StarterRules.Removed), StepOf(Standing(Listing())));
        Assert.Equal((StarterAction.AskStaff, StarterRules.Removed), StepOf(Standing(Listing(), isWithStaff: true)));

        (StarterAction, string?) StepOf(StarterRow row)
        {
            var step = Assert.Single(StarterPlanner.Plan(Input([Taken(1, Listing())], row) with { Removed = removed }));
            return (step.Action, step.Rule);
        }
    }

    [Fact]
    public void A_point_that_staff_corrected_without_an_area_gets_the_area_of_the_map_s_point()
    {
        var row = Standing(Listing(), corrected: [StarterFields.Point]);

        var step = PlanOne(Listing(), row with { Standing = row.Standing! with { LocalityId = null } });

        Assert.Equal((StarterAction.Change, Koramangala), (step.Action, step.LocalityId));
    }

    private static StarterAction SecondBeside(StarterListing second) =>
        StarterPlanner.Plan(Input([Taken(1, Listing()), Taken(2, second)]))[1].Action;

    private static (StarterAction, string?) StepOfBarred(params StarterRow[] rows)
    {
        var step = Assert.Single(StarterPlanner.Plan(
            Input([(Node(1), StarterVerdict.LeftOut(StarterRules.BarredWord))], rows)));
        return (step.Action, step.Rule);
    }

    private static StarterStep PlanOne(StarterListing listing, params StarterRow[] rows) =>
        Assert.Single(StarterPlanner.Plan(Input([Taken(1, listing)], rows)));

    private static (MapPlaceId Id, StarterVerdict Verdict) Taken(long id, StarterListing listing) =>
        (Node(id), StarterVerdict.Taken(listing));

    private static StarterPlanInput Input((MapPlaceId Id, StarterVerdict Verdict)[] places,
        params StarterRow[] rows) =>
        new(places, places.ToDictionary(place => place.Id, _ => Koramangala), rows, Catalog(),
            new StarterRemovedPlaces([], Keys()), new StarterDoubles());

    private static StarterRow Gone(long id = 1) => new(Node(id), StarterOutcomes.Gone, StarterRules.LeftTheMap, null);

    private static StarterRow Standing(StarterListing listing, long id = 1, string[]? corrected = null,
        bool isClaimed = false, bool isWithStaff = false, Guid? locality = null) =>
        new(Node(id), StarterOutcomes.Taken, null, new StarterStanding(Guid.CreateVersion7(), listing,
            locality ?? Koramangala, (corrected ?? []).ToHashSet(), isClaimed, isWithStaff));
}
