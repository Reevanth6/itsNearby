using ItsNearby.Modules.Provider;
using static ItsNearby.UnitTests.StarterTestKit;

namespace ItsNearby.UnitTests;

/// <summary>ST-083 design §9.2 (security review S-7): what the operator sees, what only the names file has.</summary>
public sealed class StarterReadReportTests
{
    private static readonly StarterMap Map = new("abc123", new DateTimeOffset(2027, 1, 1, 5, 0, 0, TimeSpan.Zero),
        [Place(), Place()]);

    [Fact]
    public void The_report_counts_by_rule_and_names_no_shop()
    {
        var waiting = Row(Listing("Usha Bakery"));

        var report = StarterReadReport.Of(Map,
        [
            new(StarterAction.Add, Node(1), Listing: Listing()), new(StarterAction.Keep, Node(2)),
            new(StarterAction.LeaveAlone, Node(3)), new(StarterAction.LeaveOut, Node(4), Rule: StarterRules.TooOld),
            new(StarterAction.LeaveOut, Node(5), Rule: StarterRules.Double),
            new(StarterAction.LeaveOut, Node(6), Rule: StarterRules.Double),
            new(StarterAction.LeaveOut, Node(7), Rule: StarterRules.BarredKind), new(StarterAction.Forget, Node(8)),
            new(StarterAction.AskStaff, Node(9), waiting, Rule: StarterRules.LeftTheMap)
        ], "places.json.names.txt");

        Assert.Equal(
            [
                "Map of 2027-01-01, 2 places, SHA-256 abc123",
                "New: 1. Changed: 0. As they were: 1. Claimed, not touched: 1.",
                "Ended: none",
                "Left out: DOUBLE 2, BARRED_KIND 1, TOO_OLD 1",
                "Nothing kept of: 1",
                $"For staff, as they are claimed or suspended: {waiting.Standing!.BusinessId} (LEFT_THE_MAP)",
                "The new and changed names are in places.json.names.txt. Delete it with the map file."
            ],
            report.ReplaceLineEndings("\n").Split('\n'));
    }

    [Fact]
    public void A_long_list_for_staff_is_cut_and_counted()
    {
        var steps = Enumerable.Range(1, StarterReadReport.MostListed + 2).Select(number =>
            new StarterStep(StarterAction.AskStaff, Node(number), Row(Listing()), Rule: StarterRules.TooOld)).ToList();

        var report = StarterReadReport.Of(Map, steps, "names");

        Assert.Contains($"{steps[19].Row!.Standing!.BusinessId} (TOO_OLD) and 2 more", report);
        Assert.DoesNotContain(steps[20].Row!.Standing!.BusinessId.ToString(), report);
        Assert.Contains("claimed or suspended: none", StarterReadReport.Of(Map, [], "names"));
    }

    [Fact]
    public void The_names_file_has_the_new_names_and_those_that_changed()
    {
        var lines = StarterReadReport.NameLinesOf(
        [
            new(StarterAction.Add, Node(1), Listing: Listing(nameKn: "ಆಶಾ")),
            new(StarterAction.Change, Node(2), Row(Listing()), Listing("Asha Bakers")),
            new(StarterAction.Change, Node(3), Row(Listing()), Listing(street: "MG Road")),
            new(StarterAction.LeaveOut, Node(4), Rule: StarterRules.TooOld)
        ]);

        Assert.Equal(["NEW\tnode/1\tAsha Bakery / ಆಶಾ", "CHANGED\tnode/2\tAsha Bakery\tAsha Bakers"], lines);
    }

    private static StarterRow Row(StarterListing listing) => new(Node(1), StarterOutcomes.Taken, null,
        new StarterStanding(Guid.CreateVersion7(), listing, null, new HashSet<string>(), false, true));
}
