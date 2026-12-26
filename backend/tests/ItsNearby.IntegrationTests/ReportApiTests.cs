using System.Diagnostics.Metrics;
using System.Net;
using System.Text;
using Dapper;
using ItsNearby.Modules.Trust;
using ItsNearby.UnitTests;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// API-70.7 (ST-071 design §1 to §5, DEC-093): anyone reports wrong information, nobody learns who did, people are
/// counted and not reports, and the limits hold. The case's rules alone are in <c>ReportTurnsTests</c>.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ReportApiTests(PostgresFixture database) : ReportTestBase(database)
{
    [Fact]
    public async Task A_guests_report_is_taken_its_text_kept_encrypted_and_the_shop_asked()
    {
        await using var host = Host();
        var shop = await PublicBranchAsync(host);

        var taken = await ReportAsync(host, new
        {
            branchId = shop.BranchId, reason = "WRONG_PHONE", details = "It should be 98450 12345"
        }, NewDevice());

        Assert.Equal(HttpStatusCode.Accepted, taken.StatusCode);
        Assert.Equal("no-store", taken.Headers.CacheControl?.ToString());
        Assert.Equal("""{"isShopAsked":true}""", await taken.Content.ReadAsStringAsync());
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var kept = await connection.QuerySingleAsync<(Guid BusinessId, int People, byte[] Details, string Event)>("""
            SELECT reported.business_id, reported.people, report.details_enc,
                   (SELECT string_agg(kind, ',') FROM trust.report_case_events WHERE case_id = reported.id)
            FROM trust.report_cases reported JOIN trust.reports report ON report.case_id = reported.id
            WHERE reported.branch_id = @BranchId
            """, new { shop.BranchId });
        Assert.Equal((shop.BusinessId, 1, "SHOP_ASKED"), (kept.BusinessId, kept.People, kept.Event));
        Assert.DoesNotContain("12345", Encoding.UTF8.GetString(kept.Details), StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_table_holds_an_account_and_no_key_is_one_that_another_table_keeps()
    {
        // Design §3: the promise "nobody learns who reported", also to someone who reads the database.
        await using var host = new ProviderApiTestHost(Database,
            overrides: new TestHostOverrides(ClientIpAddress: Grievances.NewIp()));
        var shop = await PublicBranchAsync(host);
        var signedIn = await host.SignInAsUserAsync();
        var device = NewDevice();

        Assert.Equal(HttpStatusCode.Accepted, (await ReportAsync(host,
            new { branchId = shop.BranchId, reason = Fraud, details = Words }, device, signedIn.Token)).StatusCode);
        await Grievances.TicketOfAsync(await Grievances.RaiseAsync(host.Auth, Grievances.Body(), device));

        await using var connection = await Database.DataSource.OpenConnectionAsync();
        Assert.Empty(await connection.QueryAsync<string>("""
            SELECT table_name || '.' || column_name FROM information_schema.columns
            WHERE table_schema = 'trust' AND (column_name LIKE '%user%' OR column_name LIKE '%actor%')
            """));
        Assert.Equal(0, await connection.QuerySingleAsync<int>("""
            WITH kept AS (
              SELECT device_key AS key FROM trust.report_attempts
              UNION ALL SELECT network_key FROM trust.report_attempts
              UNION ALL SELECT reporter_key FROM trust.reports UNION ALL SELECT network_key FROM trust.reports)
            SELECT count(*)::int FROM kept JOIN support.grievances grievance
              ON kept.key IN (grievance.device_key, grievance.ip_key)
            """));
        // Nor does one report table's key match the other's: the attempt can't be joined to its report.
        Assert.Equal(0, await connection.QuerySingleAsync<int>("""
            SELECT count(*)::int FROM trust.report_attempts attempt
            JOIN trust.reports report ON report.reporter_key IN (attempt.device_key, attempt.network_key)
                                      OR report.network_key IN (attempt.device_key, attempt.network_key)
            """));
    }

    [Theory]
    [InlineData("SUSPICIOUS_BEHAVIOR", "MANAGED", "ACTIVE")]
    [InlineData("OTHER", "MANAGED", "ACTIVE")]
    [InlineData("WRONG_PHONE", "UNMANAGED", "ACTIVE")]
    [InlineData("WRONG_PHONE", "MANAGED", "PERMANENTLY_CLOSED")]
    public async Task What_the_shop_isnt_asked_goes_to_staff_at_once(string reason, string management,
        string operational)
    {
        await using var host = Host();
        var shop = await PublicBranchAsync(host);
        await ExecuteAsync("""
            UPDATE provider.businesses SET management_status = @management, operational_status = @operational
            WHERE id = @BusinessId
            """, new { management, operational, shop.BusinessId });

        Assert.False(await ReportedAsync(host, shop.BranchId, reason, Words));

        Assert.True(await ScalarAsync<bool>("""
            SELECT shop_asked_at IS NULL AND staff_from = created_at FROM trust.report_cases WHERE id = @id
            """, new { id = await CaseOfAsync(shop.BranchId, reason) }));
    }

    [Fact]
    public async Task Only_a_public_shop_and_its_own_public_items_can_be_reported()
    {
        await using var host = Host();
        var shop = await PublicBranchAsync(host);
        var other = await PublicBranchAsync(host);
        var hidden = await ManagedBranchAsync(host);
        var fan = await FanAsync(shop.BranchId);
        fan["publish"] = true;
        var item = (await CreatedOfferAsync(host, shop.Owner.Token, fan)).GetProperty("id").GetGuid();
        var draftFan = await FanAsync(shop.BranchId, "Table fan", model: "Swing LX");
        var draft = (await CreatedOfferAsync(host, shop.Owner.Token, draftFan)).GetProperty("id").GetGuid();

        Task<HttpResponseMessage> PriceOf(Guid branchId, Guid offerId) =>
            ReportAsync(host, new { branchId, offerId, reason = "WRONG_PRICE" }, NewDevice());

        Assert.Equal(HttpStatusCode.NotFound, (await PriceOf(other.BranchId, item)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PriceOf(shop.BranchId, draft)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PriceOf(hidden.BranchId, item)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ReportAsync(host,
            new { branchId = hidden.BranchId, reason = "WRONG_PHONE" }, NewDevice())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ReportAsync(host,
            new { branchId = shop.BranchId, reason = "WRONG_PRICE" }, NewDevice())).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await PriceOf(shop.BranchId, item)).StatusCode);
        Assert.Equal("Havells ceiling fan", await ScalarAsync<string>(
            "SELECT offer_title FROM trust.report_cases WHERE offer_id = @item", new { item }));
    }

    [Fact]
    public async Task People_are_counted_not_reports_and_a_repeat_replaces_the_persons_own_words()
    {
        await using var host = Host();
        var shop = await PublicBranchAsync(host);
        var device = NewDevice();

        await ReportedAsync(host, shop.BranchId, details: "First words", device: device);
        await ReportedAsync(host, shop.BranchId, details: "Better words", device: device);
        await ReportedAsync(host, shop.BranchId, device: device.ToUpperInvariant()); // the same device, no words
        await ReportedAsync(host, shop.BranchId);

        var staff = await new VerificationSteps(host, Database).StaffAsync();
        var read = await StaffReadAsync(host, staff.Token, await CaseOfAsync(shop.BranchId));
        Assert.Equal(2, read.GetProperty("summary").GetProperty("people").GetInt32());
        Assert.Equal([null, "Better words"], read.GetProperty("texts").EnumerateArray()
            .Select(text => text.GetProperty("details").GetString()).Order());
    }

    [Fact]
    public async Task Two_devices_at_one_address_are_one_person()
    {
        await using var host = new ProviderApiTestHost(Database,
            overrides: new TestHostOverrides(ClientIpAddress: Grievances.NewIp()));
        var shop = await PublicBranchAsync(host);

        await ReportedAsync(host, shop.BranchId);
        await ReportedAsync(host, shop.BranchId);
        // Nor does leaving the device out make someone new.
        Assert.Equal(HttpStatusCode.Accepted,
            (await ReportAsync(host, new { branchId = shop.BranchId, reason = "WRONG_PHONE" })).StatusCode);

        Assert.Equal((1, 3), await PeopleAndStoredAsync(await CaseOfAsync(shop.BranchId)));
    }

    [Fact]
    public async Task A_report_with_no_device_and_no_address_is_still_taken()
    {
        await using var host = Host();
        var shop = await PublicBranchAsync(host);

        for (var sent = 0; sent < 2; sent++)
            Assert.Equal(HttpStatusCode.Accepted,
                (await ReportAsync(host, new { branchId = shop.BranchId, reason = "WRONG_HOURS" })).StatusCode);

        Assert.Equal((2, 2), await PeopleAndStoredAsync(await CaseOfAsync(shop.BranchId, "WRONG_HOURS")));
    }

    [Fact]
    public async Task A_case_stores_no_more_than_it_may()
    {
        await using var host = Host(("StoredPerCase", "1"));
        var shop = await PublicBranchAsync(host);

        await ReportedAsync(host, shop.BranchId);
        await ReportedAsync(host, shop.BranchId);

        Assert.Equal((1, 1), await PeopleAndStoredAsync(await CaseOfAsync(shop.BranchId)));
    }

    [Fact]
    public async Task A_device_has_three_a_day_repeats_too_and_an_address_its_own_limit()
    {
        await using var host = new ProviderApiTestHost(Database,
            new Dictionary<string, string?> { ["Trust:Reports:PerNetworkPerDay"] = "4" },
            new TestHostOverrides(ClientIpAddress: Grievances.NewIp()));
        var shop = await PublicBranchAsync(host);
        var device = NewDevice();
        var body = new { branchId = shop.BranchId, reason = "WRONG_PHONE" };
        using var metrics = new MetricCapture(host.Auth.Services.GetRequiredService<IMeterFactory>());

        for (var sent = 0; sent < 3; sent++) await ReportedAsync(host, shop.BranchId, device: device);
        var fourth = await ReportAsync(host, body, device);
        await ReportedAsync(host, shop.BranchId); // the address's fourth
        var fifth = await ReportAsync(host, body, NewDevice());

        foreach (var refused in new[] { fourth, fifth })
        {
            Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
            Assert.InRange(refused.Headers.RetryAfter!.Delta!.Value, TimeSpan.FromHours(23), TimeSpan.FromDays(1));
        }
        Assert.Equal((1, 1), (Refused(metrics, "device"), Refused(metrics, "network")));
    }

    [Fact]
    public async Task Everyones_limit_leaves_room_for_frauds()
    {
        await using var host = Host(("EveryonePerHour", "1"));
        var shop = await PublicBranchAsync(host);
        using var metrics = new MetricCapture(host.Auth.Services.GetRequiredService<IMeterFactory>());
        // The first fills the hour, if another test's reports haven't already.
        await ReportAsync(host, new { branchId = shop.BranchId, reason = "WRONG_PHONE" }, NewDevice());

        var refused = await ReportAsync(host, new { branchId = shop.BranchId, reason = "WRONG_HOURS" }, NewDevice());

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.False(await ReportedAsync(host, shop.BranchId, Fraud, Words));
        Assert.InRange(Refused(metrics, "everyone"), 1, 2);
    }

    [Fact]
    public async Task A_shop_has_a_days_number_of_new_cases_and_frauds_have_their_own()
    {
        await using var host = Host(("NewCasesPerBranchPerDay", "1"));
        var shop = await PublicBranchAsync(host);
        using var metrics = new MetricCapture(host.Auth.Services.GetRequiredService<IMeterFactory>());

        await ReportedAsync(host, shop.BranchId);
        var another = await ReportAsync(host, new { branchId = shop.BranchId, reason = "WRONG_HOURS" }, NewDevice());
        await ReportedAsync(host, shop.BranchId); // the same thing again is no new case
        await ReportedAsync(host, shop.BranchId, Fraud, Words);

        Assert.Equal(HttpStatusCode.TooManyRequests, another.StatusCode);
        Assert.NotNull(another.Headers.RetryAfter);
        Assert.Equal(1, Refused(metrics, "branch"));
        // A refused report isn't counted towards anyone's day.
        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT count(*)::int FROM trust.report_cases WHERE branch_id = @BranchId AND reason <> @Fraud",
            new { shop.BranchId, Fraud }));
    }

    [Fact]
    public async Task The_person_a_false_answer_would_silence_takes_it_to_staff()
    {
        await using var host = Host();
        var shop = await PublicBranchAsync(host);
        var device = NewDevice();
        await ReportedAsync(host, shop.BranchId, device: device);
        var caseId = await CaseOfAsync(shop.BranchId);
        await AnsweredAsync(host, shop.Owner.Token, caseId, "FIXED");

        await ReportedAsync(host, shop.BranchId, device: device);

        Assert.Equal(caseId, await CaseOfAsync(shop.BranchId));
        Assert.Equal((1, 1), await PeopleAndStoredAsync(caseId));
        Assert.Equal("SHOP_ASKED,SHOP_ANSWERED,REOPENED", await EventsOfAsync(caseId));
        Assert.True(await ScalarAsync<bool>("""
            SELECT status = 'OPEN' AND staff_from <= now() AND shop_answered_at IS NOT NULL
            FROM trust.report_cases WHERE id = @caseId
            """, new { caseId }));
    }

    [Fact]
    public async Task Someone_new_has_the_shop_asked_again()
    {
        await using var host = Host();
        var shop = await PublicBranchAsync(host);
        await ReportedAsync(host, shop.BranchId);
        var caseId = await CaseOfAsync(shop.BranchId);
        await AnsweredAsync(host, shop.Owner.Token, caseId, "RIGHT");

        await ReportedAsync(host, shop.BranchId);

        Assert.Equal((2, 2), await PeopleAndStoredAsync(caseId));
        Assert.Equal("SHOP_ASKED,SHOP_ANSWERED,REOPENED,SHOP_ASKED", await EventsOfAsync(caseId));
        Assert.Single(await ShopReportsAsync(host, shop.Owner.Token, shop.BusinessId));
    }

    [Fact]
    public async Task After_staff_close_a_case_the_same_thing_starts_a_new_one()
    {
        await using var host = Host();
        var shop = await PublicBranchAsync(host);
        var staff = await new VerificationSteps(host, Database).StaffAsync();
        await ReportedAsync(host, shop.BranchId);
        var first = await CaseOfAsync(shop.BranchId);
        Assert.Equal(HttpStatusCode.OK,
            (await StaffActAsync(host, staff.Token, first, "decision", new { outcome = "NOTHING_WRONG" })).StatusCode);

        await ReportedAsync(host, shop.BranchId);

        Assert.NotEqual(first, await CaseOfAsync(shop.BranchId));
    }

    [Fact]
    public async Task Two_first_reports_at_one_moment_make_one_case()
    {
        // CS-48: both wait here for the subject's lock, so each has read nothing yet when the other writes.
        await using var host = Host();
        var shop = await PublicBranchAsync(host);
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var holding = await connection.BeginTransactionAsync();
        await connection.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))",
            new { key = $"trust.report:subject:{shop.BranchId}:WRONG_PHONE" }, holding);

        var both = Task.WhenAll(ReportedAsync(host, shop.BranchId), ReportedAsync(host, shop.BranchId));
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(Database.DataSource, connection.ProcessID, 2));
        await holding.CommitAsync();
        await both;

        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT count(*)::int FROM trust.report_cases WHERE branch_id = @BranchId", new { shop.BranchId }));
        Assert.Equal((2, 2), await PeopleAndStoredAsync(await CaseOfAsync(shop.BranchId)));
    }

    private async Task<(int People, int Stored)> PeopleAndStoredAsync(Guid caseId)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<(int, int)>("""
            SELECT people, (SELECT count(*)::int FROM trust.reports WHERE case_id = @caseId)
            FROM trust.report_cases WHERE id = @caseId
            """, new { caseId });
    }

    private Task<string> EventsOfAsync(Guid caseId) => ScalarAsync<string>("""
        SELECT string_agg(kind, ',' ORDER BY created_at, id) FROM trust.report_case_events WHERE case_id = @caseId
        """, new { caseId });

    private static double Refused(MetricCapture metrics, string limit) =>
        metrics.Sum(ReportMetrics.ReportsRefused, (ReportMetrics.LimitTag, limit));
}
