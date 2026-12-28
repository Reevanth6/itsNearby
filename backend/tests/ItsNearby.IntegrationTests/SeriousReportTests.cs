using System.Net;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Trust;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// DEC-104 item 2 (01 §3.6 f_trust, RPT-02.1): what counts as a serious report. A possible fraud, from three different
/// people, while staff still have time to decide; nothing else, so that a rival can't put a shop down for long.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SeriousReportTests(PostgresFixture database) : ReportTestBase(database)
{
    [Fact]
    public async Task Three_people_saying_fraud_make_a_serious_report_and_two_do_not()
    {
        await using var host = Host();
        var shop = await PublicBranchAsync(host);
        var device = NewDevice();
        await ReportedAsync(host, shop.BranchId, Fraud, Words, device);
        await ReportedAsync(host, shop.BranchId, Fraud, Words);
        await ReportedAsync(host, shop.BranchId, Fraud, Words, device); // the first person again
        Assert.False(await IsSeriousAsync(shop.BranchId));

        await ReportedAsync(host, shop.BranchId, Fraud, Words);

        Assert.True(await IsSeriousAsync(shop.BranchId));
    }

    [Fact]
    public async Task Three_people_at_one_address_are_one_person()
    {
        await using var host = new ProviderApiTestHost(Database,
            overrides: new TestHostOverrides(ClientIpAddress: Grievances.NewIp()));
        var shop = await PublicBranchAsync(host);

        for (var person = 0; person < 3; person++) await ReportedAsync(host, shop.BranchId, Fraud, Words);

        Assert.False(await IsSeriousAsync(shop.BranchId));
    }

    [Fact]
    public async Task No_other_reason_is_serious_however_many_people_say_it()
    {
        await using var host = Host();
        var shop = await PublicBranchAsync(host);

        for (var person = 0; person < 3; person++)
        {
            await ReportedAsync(host, shop.BranchId, "OTHER", Words);
            await ReportedAsync(host, shop.BranchId, "PERMANENTLY_CLOSED");
        }

        Assert.False(await IsSeriousAsync(shop.BranchId));
    }

    [Fact]
    public async Task A_report_on_an_item_names_the_item_and_not_its_shop()
    {
        await using var host = Host();
        var shop = await PublicBranchAsync(host);
        var body = await FanAsync(shop.BranchId);
        body["publish"] = true;
        var offerId = (await CreatedOfferAsync(host, shop.Owner.Token, body)).GetProperty("id").GetGuid();

        for (var person = 0; person < 3; person++)
            await ReportedAsync(host, shop.BranchId, Fraud, Words, offerId: offerId);

        Assert.Equal((true, false), (await IsSeriousAsync(offerId), await IsSeriousAsync(shop.BranchId)));
    }

    [Fact]
    public async Task It_ends_when_staff_decide()
    {
        await using var host = Host();
        var staff = await new VerificationSteps(host, Database).StaffAsync();
        var shop = await PublicBranchAsync(host);
        for (var person = 0; person < 3; person++) await ReportedAsync(host, shop.BranchId, Fraud, Words);

        var decided = await StaffActAsync(host, staff.Token, await CaseOfAsync(shop.BranchId, Fraud), "decision",
            new { outcome = "NOTHING_WRONG" });

        Assert.Equal(HttpStatusCode.OK, decided.StatusCode);
        Assert.False(await IsSeriousAsync(shop.BranchId));
    }

    [Fact]
    public async Task It_ends_when_the_staffs_day_is_over_and_they_have_not_decided()
    {
        // RPT-02.4: 24 hours from the first report, whenever the third person came.
        await using var host = Host();
        var shop = await PublicBranchAsync(host);
        for (var person = 0; person < 3; person++) await ReportedAsync(host, shop.BranchId, Fraud, Words);

        Assert.True(await IsSeriousAsync(shop.BranchId, DateTimeOffset.UtcNow.AddHours(23.9)));
        Assert.False(await IsSeriousAsync(shop.BranchId, DateTimeOffset.UtcNow.AddHours(24.1)));
    }

    private async Task<bool> IsSeriousAsync(Guid subjectId, DateTimeOffset? at = null) =>
        (await new SeriousReports(new NpgsqlConnectionFactory(Database.DataSource), new ReportOptions())
            .SubjectsAsync(at ?? DateTimeOffset.UtcNow, CancellationToken.None)).Contains(subjectId);
}
