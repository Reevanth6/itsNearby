using System.Text.Json;
using ItsNearby.Modules.Search;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// DEC-104 item 2, through the search: several people's word that a shop may be a fraud puts it a little lower, hides
/// nothing, and is told to nobody.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SeriousReportSearchTests(PostgresFixture database) : SearchApiTestBase(database), IAsyncLifetime
{
    private const string NearerTitle = "Havells ceiling fan";
    private const string FartherTitle = "Usha ceiling fan";

    private readonly SearchDocumentFacts nearer = OfferAt(1, NearerTitle) with { IsVerifiedProvider = true };
    private readonly SearchDocumentFacts farther = OfferAt(1.5, FartherTitle) with { IsVerifiedProvider = true };

    public Task InitializeAsync() => SeedAsync([nearer, farther]);

    public Task DisposeAsync() =>
        ExecuteAsync("DELETE FROM trust.report_cases WHERE branch_id = @BranchId", new { nearer.BranchId });

    [Theory]
    [InlineData(3, 1, true)]
    [InlineData(2, 1, false)]   // too few people
    [InlineData(3, -1, false)]  // the staff's time is over
    public async Task A_shop_under_a_serious_report_comes_after_its_near_equal(int people, int hoursLeft,
        bool isLower)
    {
        await using var api = Api();
        var client = api.CreateClient();
        var before = await SearchAsync(client, Near("ceiling fan"));
        Assert.Equal([nearer.Id, farther.Id], IdsOf(before));

        await ReportAsync(people, hoursLeft);
        var after = await SearchAsync(client, Near("ceiling fan"));

        Assert.Equal(isLower ? [farther.Id, nearer.Id] : [nearer.Id, farther.Id], IdsOf(after));
        // The same card, to the letter: still there, still verified, with no word of the reports.
        Assert.Equal(CardOf(before), CardOf(after));
        Assert.DoesNotContain("report", after.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    private string CardOf(JsonElement answer) => ResultsOf(answer)
        .Single(card => card.GetProperty("offerId").GetGuid() == nearer.Id).GetRawText();

    private Task ReportAsync(int people, int hoursLeft) => ExecuteAsync("""
        INSERT INTO trust.report_cases (id, business_id, branch_id, reason, people, last_reported_at, staff_from,
            staff_due_at, created_at)
        VALUES (gen_random_uuid(), @BusinessId, @BranchId, 'SUSPICIOUS_BEHAVIOR', @people, now(), now(),
            now() + make_interval(hours => @hoursLeft), now())
        """, new { nearer.BusinessId, nearer.BranchId, people, hoursLeft });
}
