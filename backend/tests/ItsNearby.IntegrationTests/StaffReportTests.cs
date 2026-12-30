using System.Net;
using System.Text;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// API-90.8 (ST-071 design §2 to §4): the staff's list says why each case is theirs, a case shows what was said and
/// done, and staff close it or ask the shop again, audited. Nobody handles, or even sees, a case about a business of
/// their own (J10).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class StaffReportTests(PostgresFixture database) : ReportTestBase(database)
{
    private static readonly DateTimeOffset Later = DateTimeOffset.UtcNow.AddYears(5);
    private static readonly Guid Koramangala = Guid.Parse("0193a000-0000-7000-8000-000000000002");

    [Fact]
    public async Task Only_verified_staff_reach_the_reports()
    {
        await using var host = Host();
        var customer = await host.SignInAsync();
        var unverified = await new VerificationSteps(host, Database).StaffAsync(isVerified: false);

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await host.Auth.Client.GetAsync($"{StaffPath}?view=STAFF")).StatusCode);
        foreach (var token in new[] { customer, unverified.Token })
            Assert.Equal(HttpStatusCode.Forbidden,
                (await host.SendAsync(HttpMethod.Get, $"{StaffPath}?view=STAFF", token)).StatusCode);
    }

    [Fact]
    public async Task Each_case_says_whose_turn_it_is_and_why()
    {
        await using var host = Host();
        var staff = await new VerificationSteps(host, Database).StaffAsync();
        var shop = await PublicBranchAsync(host);
        var owner = shop.Owner.Token;
        var device = NewDevice();
        await ReportedAsync(host, shop.BranchId, Fraud, Words);
        await ReportedAsync(host, shop.BranchId, "WRONG_HOURS"); // with the shop
        await ReportedAsync(host, shop.BranchId, "PERMANENTLY_CLOSED"); // no answer in its three days
        await PassShopsDaysAsync(await CaseOfAsync(shop.BranchId, "PERMANENTLY_CLOSED"));
        for (var person = 0; person < 3; person++) await ReportedAsync(host, shop.BranchId); // the phone: 3 disagree
        await AnsweredAsync(host, owner, await CaseOfAsync(shop.BranchId), "RIGHT");
        await ReportedAsync(host, shop.BranchId, "WRONG_COVERAGE", device: device); // said again after "fixed"
        await AnsweredAsync(host, owner, await CaseOfAsync(shop.BranchId, "WRONG_COVERAGE"), "FIXED");
        await ReportedAsync(host, shop.BranchId, "WRONG_COVERAGE", device: device);
        await ReportedAsync(host, shop.BranchId, "WRONG_LOCATION"); // answered late
        var late = await CaseOfAsync(shop.BranchId, "WRONG_LOCATION");
        await PassShopsDaysAsync(late);
        await AnsweredAsync(host, owner, late, "FIXED");
        var nobodys = await PublicBranchAsync(host);
        await ExecuteAsync("UPDATE provider.businesses SET management_status = 'UNMANAGED' WHERE id = @BusinessId",
            new { nobodys.BusinessId });
        await ReportedAsync(host, nobodys.BranchId);

        var counts = await CountsAsync(host, staff.Token);
        Assert.True(counts is { Staff: >= 6, Shop: >= 1 }, $"{counts}");
        var theirs = await WhysAsync(host, staff.Token, "STAFF", shop, nobodys);
        var withShop = await WhysAsync(host, staff.Token, "SHOP", shop, nobodys);

        Assert.Equal(["PERMANENTLY_CLOSED NO_ANSWER", "SUSPICIOUS_BEHAVIOR STAFF_ONLY", "WRONG_COVERAGE REPORTED_AGAIN",
            "WRONG_LOCATION SHOP_ANSWERED", "WRONG_PHONE NOBODY_TO_ASK", "WRONG_PHONE PEOPLE_DISAGREE"], theirs);
        Assert.Equal(["WRONG_HOURS "], withShop);
    }

    [Fact]
    public async Task The_lists_page_by_deadline_and_the_closed_by_the_newest()
    {
        await using var host = Host();
        var staff = await new VerificationSteps(host, Database).StaffAsync();
        var shop = await PublicBranchAsync(host);
        // Far in the future, so that these sort after every other test's.
        var cases = new List<Guid>();
        foreach (var reason in new[] { "WRONG_PHONE", "WRONG_HOURS", "WRONG_LOCATION" })
        {
            await ReportedAsync(host, shop.BranchId, reason);
            cases.Add(await CaseOfAsync(shop.BranchId, reason));
            await ExecuteAsync("UPDATE trust.report_cases SET staff_due_at = @due WHERE id = @id",
                new { due = Later.AddDays(cases.Count), id = cases[^1] });
        }

        Assert.Equal(cases, await PagedAsync(host, staff.Token, "SHOP", cases));
        for (var index = 0; index < cases.Count; index++)
            await ExecuteAsync("""
                UPDATE trust.report_cases SET status = 'CLOSED', outcome = 'FIXED', closed_at = @at WHERE id = @id
                """, new { at = Later.AddDays(index), id = cases[index] });
        Assert.Equal(cases.AsEnumerable().Reverse(), await PagedAsync(host, staff.Token, "CLOSED", cases));

        foreach (var bad in new[] { "", "?view=ALL", "?view=STAFF&limit=0", "?view=STAFF&limit=101",
                     "?view=STAFF&cursor=%40%40", "?view=STAFF&cursor=YWJj",
                     "?view=STAFF&cursor=" + CursorOf("1:not-a-guid"),
                     "?view=STAFF&cursor=" + CursorOf("x:" + shop.BranchId),
                     "?view=STAFF&cursor=" + CursorOf($"-1:{shop.BranchId}"),
                     "?view=STAFF&cursor=" + CursorOf($"{DateTime.MaxValue.Ticks + 1}:{shop.BranchId}") })
            Assert.Equal(HttpStatusCode.BadRequest,
                (await host.SendAsync(HttpMethod.Get, StaffPath + bad, staff.Token)).StatusCode);
    }

    [Fact]
    public async Task A_case_shows_what_customers_see_what_people_said_and_what_was_done()
    {
        await using var host = Host();
        var staff = await new VerificationSteps(host, Database).StaffAsync();
        var shop = await PublicBranchAsync(host);
        await ReportedAsync(host, shop.BranchId, details: "Someone else answers");
        var caseId = await CaseOfAsync(shop.BranchId);
        await ExecuteAsync("UPDATE provider.branches SET locality_id = @Koramangala WHERE id = @BranchId",
            new { Koramangala, shop.BranchId });

        var read = await StaffReadAsync(host, staff.Token, caseId);

        Assert.Equal("Meera Tailoring Works, Koramangala", WhereOf(read));
        Assert.Equal("Koramangala", read.GetProperty("now").GetProperty("localityName").GetString());
        Assert.Equal("SERVICE_AREA_ONLY", read.GetProperty("now").GetProperty("locationType").GetString());
        Assert.Null(read.GetProperty("now").GetProperty("address").GetString()); // LOC-05 holds for staff here too
        Assert.Equal("Someone else answers",
            Assert.Single(read.GetProperty("texts").EnumerateArray()).GetProperty("details").GetString());
        Assert.Equal("SHOP_ASKED",
            Assert.Single(read.GetProperty("history").EnumerateArray()).GetProperty("kind").GetString());
        Assert.False(read.GetProperty("canAskShop").GetBoolean()); // it is being asked

        await SuspendAsync(shop.BusinessId);
        var suspended = await StaffReadAsync(host, staff.Token, caseId);
        Assert.Equal(JsonValueKind.Null, suspended.GetProperty("now").ValueKind);
        Assert.Equal("Meera Tailoring Works, ", WhereOf(suspended));
        Assert.Equal(HttpStatusCode.NotFound,
            (await host.SendAsync(HttpMethod.Get, $"{StaffPath}/{Guid.CreateVersion7()}", staff.Token)).StatusCode);

        // A business that isn't there takes neither its case nor the list with it.
        await ExecuteAsync("UPDATE trust.report_cases SET business_id = gen_random_uuid() WHERE id = @caseId",
            new { caseId });
        Assert.Equal("A business that is gone, ", WhereOf(await StaffReadAsync(host, staff.Token, caseId)));
        Assert.Equal(["WRONG_PHONE "], await WhysAsync(host, staff.Token, "SHOP", shop));
    }

    [Fact]
    public async Task A_case_about_an_item_shows_its_price_and_when_the_shop_confirmed_it() // BUG-055
    {
        await using var host = Host();
        var staff = await new VerificationSteps(host, Database).StaffAsync();
        var shop = await PublicBranchAsync(host);
        var fan = await FanAsync(shop.BranchId);
        fan["publish"] = true;
        var offerId = (await CreatedOfferAsync(host, shop.Owner.Token, fan)).GetProperty("id").GetGuid();
        await ReportedAsync(host, shop.BranchId, "WRONG_PRICE", "It costs 2,999", offerId: offerId);
        await ReportedAsync(host, shop.BranchId);
        var caseId = await CaseOfAsync(offerId, "WRONG_PRICE");

        var shown = await ProviderApiTestHost.JsonAsync(await host.Auth.Client.GetAsync($"/v1/offers/{offerId}"));
        var item = (await StaffReadAsync(host, staff.Token, caseId)).GetProperty("offerNow");

        Assert.Equal(offerId, item.GetProperty("id").GetGuid()); // and the customer's own page says the same
        foreach (var field in new[] { "type", "amount", "confirmedAt", "freshness" })
            Assert.Equal(shown.GetProperty("price").GetProperty(field).ToString(),
                item.GetProperty("price").GetProperty(field).ToString());
        Assert.Equal(JsonValueKind.String, item.GetProperty("price").GetProperty("confirmedAt").ValueKind);
        Assert.Equal(JsonValueKind.Null, (await StaffReadAsync(host, staff.Token, await CaseOfAsync(shop.BranchId)))
            .GetProperty("offerNow").ValueKind);

        // The decision's answer is the case too; an item that is gone from the shop's page has no price to show.
        await ExecuteAsync("UPDATE catalog.offers SET status = 'SUSPENDED' WHERE id = @offerId", new { offerId });
        var closed = await StaffActAsync(host, staff.Token, caseId, "decision", new { outcome = "NOTHING_WRONG" });
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        Assert.Equal(JsonValueKind.Null,
            (await ProviderApiTestHost.JsonAsync(closed)).GetProperty("offerNow").ValueKind);
    }

    [Fact]
    public async Task The_history_is_in_the_order_it_was_written_even_within_one_moment()
    {
        await using var host = Host();
        var staff = await new VerificationSteps(host, Database).StaffAsync();
        var shop = await PublicBranchAsync(host);
        await ReportedAsync(host, shop.BranchId);
        var caseId = await CaseOfAsync(shop.BranchId);
        // One report can write two entries at one moment, and their ids fall in either order.
        await ExecuteAsync("""
            INSERT INTO trust.report_case_events (id, case_id, kind, created_at)
            VALUES (@last, @caseId, 'REOPENED', @at), (@first, @caseId, 'SHOP_ASKED', @at)
            """, new { last = IdStarting("ffffffff"), first = IdStarting("00000000"), caseId, at = Later });

        var history = (await StaffReadAsync(host, staff.Token, caseId)).GetProperty("history").EnumerateArray();

        Assert.Equal(["SHOP_ASKED", "REOPENED", "SHOP_ASKED"],
            history.Select(entry => entry.GetProperty("kind").GetString()!));
    }

    private static Guid IdStarting(string first) => Guid.Parse(first + Guid.NewGuid().ToString()[first.Length..]);

    [Fact]
    public async Task Closing_a_case_is_audited_and_its_note_kept_encrypted()
    {
        await using var host = Host();
        var staff = await new VerificationSteps(host, Database).StaffAsync();
        var shop = await PublicBranchAsync(host);
        await ReportedAsync(host, shop.BranchId, Fraud, Words);
        var caseId = await CaseOfAsync(shop.BranchId, Fraud);

        var closed = await StaffActAsync(host, staff.Token, caseId, "decision",
            new { outcome = "STAFF_ACTED", note = "Rang +919845012345 twice" });

        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        var last = (await ProviderApiTestHost.JsonAsync(closed)).GetProperty("history").EnumerateArray().Last();
        Assert.Equal(("STAFF_CLOSED", "STAFF_ACTED", "Rang +919845012345 twice"), (last.GetProperty("kind").GetString(),
            last.GetProperty("code").GetString(), last.GetProperty("note").GetString()));
        Assert.Equal(["REPORT_DECIDED MODERATION USER"],
            await TestAudit.RowsAboutAsync(Database.DataSource, caseId.ToString()));
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var audited = await connection.QuerySingleAsync<(string Code, string Text, Guid Business)>(
            "SELECT reason_code, reason_text, business_id FROM admin.audit_events WHERE target_id = @caseId",
            new { caseId });
        Assert.Equal(("STAFF_ACTED", shop.BusinessId), (audited.Code, audited.Business));
        Assert.DoesNotContain("9845012345", audited.Text, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await StaffActAsync(host, staff.Token, caseId, "decision",
            new { outcome = "FIXED" })).StatusCode);
    }

    [Fact]
    public async Task A_bad_or_stale_decision_is_refused()
    {
        await using var host = Host();
        var staff = await new VerificationSteps(host, Database).StaffAsync();
        var shop = await PublicBranchAsync(host);
        await ReportedAsync(host, shop.BranchId);
        var caseId = await CaseOfAsync(shop.BranchId);

        async Task<HttpStatusCode> DecideAsync(object body, string? version = null, Guid? id = null) =>
            (await StaffActAsync(host, staff.Token, id ?? caseId, "decision", body, version)).StatusCode;

        Assert.Equal(HttpStatusCode.BadRequest, await DecideAsync(new { outcome = "SHOP_FIXED" })); // the shop's word
        Assert.Equal(HttpStatusCode.BadRequest, await DecideAsync(new { }));
        Assert.Equal(HttpStatusCode.BadRequest,
            await DecideAsync(new { outcome = "FIXED", note = new string('a', 1001) }));
        Assert.Equal(HttpStatusCode.PreconditionRequired, await DecideAsync(new { outcome = "FIXED" }, ""));
        Assert.Equal(HttpStatusCode.PreconditionFailed, await DecideAsync(new { outcome = "FIXED" }, "9"));
        Assert.Equal(HttpStatusCode.NotFound, await DecideAsync(new { outcome = "FIXED" }, null,
            Guid.CreateVersion7()));
    }

    [Fact]
    public async Task Staff_ask_the_shop_again_and_its_answer_comes_back_to_them()
    {
        await using var host = Host();
        var staff = await new VerificationSteps(host, Database).StaffAsync();
        var shop = await PublicBranchAsync(host);
        for (var person = 0; person < 3; person++) await ReportedAsync(host, shop.BranchId);
        var caseId = await CaseOfAsync(shop.BranchId);
        await AnsweredAsync(host, shop.Owner.Token, caseId, "RIGHT");
        Assert.True((await StaffReadAsync(host, staff.Token, caseId)).GetProperty("canAskShop").GetBoolean());

        Assert.Equal(HttpStatusCode.OK, (await StaffActAsync(host, staff.Token, caseId, "ask-shop")).StatusCode);
        Assert.Contains("WRONG_PHONE ", await WhysAsync(host, staff.Token, "SHOP", shop));
        await AnsweredAsync(host, shop.Owner.Token, caseId, "FIXED");

        Assert.Equal(["WRONG_PHONE SHOP_ANSWERED"], await WhysAsync(host, staff.Token, "STAFF", shop));
        Assert.Equal(["REPORT_SHOP_ASKED MODERATION USER"],
            await TestAudit.RowsAboutAsync(Database.DataSource, caseId.ToString()));
    }

    [Fact]
    public async Task A_shop_isnt_asked_about_a_fraud_nor_twice_nor_when_nobody_answers_for_it()
    {
        await using var host = Host();
        var staff = await new VerificationSteps(host, Database).StaffAsync();
        var shop = await PublicBranchAsync(host);
        await ReportedAsync(host, shop.BranchId, Fraud, Words);
        await ReportedAsync(host, shop.BranchId); // being asked already
        for (var person = 0; person < 3; person++) await ReportedAsync(host, shop.BranchId, "WRONG_HOURS");
        await AnsweredAsync(host, shop.Owner.Token, await CaseOfAsync(shop.BranchId, "WRONG_HOURS"), "RIGHT");
        await ExecuteAsync("UPDATE provider.businesses SET management_status = 'UNMANAGED' WHERE id = @BusinessId",
            new { shop.BusinessId });

        foreach (var reason in new[] { Fraud, "WRONG_PHONE", "WRONG_HOURS" })
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await StaffActAsync(host, staff.Token,
                await CaseOfAsync(shop.BranchId, reason), "ask-shop")).StatusCode);
    }

    [Theory]
    [InlineData("role")]
    [InlineData("ended role")]
    [InlineData("creator")]
    [InlineData("claim")]
    public async Task Staff_with_a_part_in_the_business_see_nothing_of_its_reports(string part)
    {
        await using var host = Host();
        var shop = await PublicBranchAsync(host);
        var party = await new VerificationSteps(host, Database).StaffAsync();
        await MakePartyAsync(part, party.UserId, shop);
        await ReportedAsync(host, shop.BranchId, Fraud, Words);
        var caseId = await CaseOfAsync(shop.BranchId, Fraud);

        Assert.Empty(await WhysAsync(host, party.Token, "STAFF", shop));
        var everyones = await CountsAsync(host, (await new VerificationSteps(host, Database).StaffAsync()).Token);
        Assert.Equal((everyones.Staff - 1, everyones.Shop), await CountsAsync(host, party.Token));
        var read = await host.SendAsync(HttpMethod.Get, $"{StaffPath}/{caseId}", party.Token);
        var decided = await StaffActAsync(host, party.Token, caseId, "decision", new { outcome = "NOT_GENUINE" });

        foreach (var refused in new[] { read, decided })
        {
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(refused));
        }
        // Reading the case back is refused too, so the answer alone wouldn't show a decision that was taken.
        Assert.Equal("OPEN", await ScalarAsync<string>("SELECT status FROM trust.report_cases WHERE id = @caseId",
            new { caseId }));
    }

    [Fact]
    public async Task A_grievance_links_only_to_a_report_that_exists()
    {
        // DEC-048: the check waited for this story.
        await using var host = Host();
        var steps = new GrievanceStaffSteps(host, Database);
        var staff = await steps.Staff.StaffAsync();
        var shop = await PublicBranchAsync(host);
        await ReportedAsync(host, shop.BranchId);
        var grievance = await steps.RaiseAsync();

        Task<HttpResponseMessage> LinkAsync(Guid caseId) => steps.ActAsync(staff.Token, grievance, "decision", new
        {
            outcome = "RESOLVED", reasonCode = "CONTENT_CORRECTED", note = "The phone number was put right.",
            linkedModerationCaseId = caseId
        });

        var unknown = await LinkAsync(Guid.CreateVersion7());
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Contains("names no report", await unknown.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, (await LinkAsync(await CaseOfAsync(shop.BranchId))).StatusCode);
    }

    private Task MakePartyAsync(string part, Guid userId, OfferBranch shop) => part switch
    {
        "role" => GrantAsync(userId, "BRANCH_MANAGER", shop.BusinessIdText, shop.BranchId),
        "ended role" => ExecuteAsync("""
            INSERT INTO identity.role_assignments (id, user_id, role, business_id, branch_id, granted_reason, status)
            VALUES (@id, @userId, 'BRANCH_MANAGER', @BusinessId, @BranchId, 'integration test', 'REVOKED')
            """, new { id = Guid.CreateVersion7(), userId, shop.BusinessId, shop.BranchId }),
        "creator" => ExecuteAsync("UPDATE provider.businesses SET created_by = @userId WHERE id = @BusinessId",
            new { userId, shop.BusinessId }),
        _ => ExecuteAsync("""
            INSERT INTO provider.claims (id, business_id, claimant_user_id, claim_type, relationship, status)
            VALUES (@id, @BusinessId, @userId, 'RECLAIM_UNMANAGED', 'OWNER', 'REJECTED')
            """, new { id = Guid.CreateVersion7(), userId, shop.BusinessId })
    };

    private static async Task<(int Staff, int Shop)> CountsAsync(ProviderApiTestHost host, string token)
    {
        var counted = await host.SendAsync(HttpMethod.Get, $"{StaffPath}/counts", token);
        Assert.Equal(HttpStatusCode.OK, counted.StatusCode);
        var counts = await ProviderApiTestHost.JsonAsync(counted);
        return (counts.GetProperty("staff").GetInt32(), counts.GetProperty("shop").GetInt32());
    }

    /// <summary>"REASON WHY" for each of these shops' cases in a view, sorted.</summary>
    private static async Task<List<string>> WhysAsync(ProviderApiTestHost host, string token, string view,
        params OfferBranch[] shops)
    {
        var found = new List<string>();
        for (var cursor = ""; ;)
        {
            var listed = await host.SendAsync(HttpMethod.Get, $"{StaffPath}?view={view}&limit=100{cursor}", token);
            Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
            var page = await ProviderApiTestHost.JsonAsync(listed);
            foreach (var item in page.GetProperty("items").EnumerateArray())
            {
                var read = await StaffReadAsync(host, token, item.GetProperty("id").GetGuid());
                if (shops.Any(shop => shop.BranchId == read.GetProperty("branchId").GetGuid()))
                    found.Add($"{item.GetProperty("reason").GetString()} {item.GetProperty("why").GetString()}");
            }
            if (page.GetProperty("nextCursor").GetString() is not { } next) return [.. found.Order()];
            cursor = "&cursor=" + Uri.EscapeDataString(next);
        }
    }

    /// <summary>These cases in the order of a view read one at a time.</summary>
    private static async Task<List<Guid>> PagedAsync(ProviderApiTestHost host, string token, string view,
        List<Guid> cases)
    {
        var seen = new List<Guid>();
        for (var cursor = ""; ;)
        {
            var page = await ProviderApiTestHost.JsonAsync(await host.SendAsync(HttpMethod.Get,
                $"{StaffPath}?view={view}&limit=1{cursor}", token));
            seen.AddRange(page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid())
                .Where(cases.Contains));
            if (seen.Count == cases.Count || page.GetProperty("nextCursor").GetString() is not { } next) return seen;
            cursor = "&cursor=" + Uri.EscapeDataString(next);
        }
    }

    /// <summary>The business and the locality that a case's summary names.</summary>
    private static string WhereOf(JsonElement read) => string.Join(", ", new[] { "businessName", "localityName" }
        .Select(name => read.GetProperty("summary").GetProperty(name).GetString()));

    private static string CursorOf(string position) =>
        Uri.EscapeDataString(Convert.ToBase64String(Encoding.UTF8.GetBytes(position)));
}
