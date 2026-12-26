using System.Net;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// API-70.9, API-70.10 (ST-071 design §2 to §4): the shop learns what is said to be wrong, by how many people and on
/// which day, and answers once. Never a text, a person, a possible fraud or "something else" (RPT-01.2, AC-RPT-01).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ShopReportTests(PostgresFixture database) : ReportTestBase(database)
{
    [Fact]
    public async Task A_shop_sees_what_is_wrong_how_many_say_so_and_the_day_and_nothing_else()
    {
        await using var host = Host();
        var shop = await PublicBranchAsync(host);
        await AddPhoneAsync(shop.BranchId, "+919845012340");
        await ReportedAsync(host, shop.BranchId, details: "Asha here, it should be 98450 12345");
        await ReportedAsync(host, shop.BranchId);
        await ReportedAsync(host, shop.BranchId, "WRONG_HOURS");
        await ReportedAsync(host, shop.BranchId, Fraud, Words);
        await ReportedAsync(host, shop.BranchId, "OTHER", Words);

        var reports = await ShopReportsAsync(host, shop.Owner.Token, shop.BusinessId);

        Assert.Equal(["WRONG_PHONE", "WRONG_HOURS"],
            reports.Select(report => report.GetProperty("reason").GetString()));
        var phone = reports[0];
        Assert.Equal(["answerBy", "branchId", "currentPhone", "id", "lastReportedOn", "offer", "people", "reason",
            "version"], phone.EnumerateObject().Select(field => field.Name).Order());
        Assert.Equal((2, "+919845012340"),
            (phone.GetProperty("people").GetInt32(), phone.GetProperty("currentPhone").GetString()));
        // The day in India, not the hour: a small shop knows who came in at four.
        Assert.Equal(DateOnly.FromDateTime(host.Auth.Clock.UtcNow.ToOffset(TimeSpan.FromHours(5.5)).DateTime)
            .ToString("yyyy-MM-dd"), phone.GetProperty("lastReportedOn").GetString());
        Assert.Null(reports[1].GetProperty("currentPhone").GetString());
        Assert.DoesNotContain("Asha", string.Join("", reports.Select(report => report.GetRawText())));
    }

    [Fact]
    public async Task An_items_report_names_it_by_the_title_it_had()
    {
        await using var host = Host();
        var shop = await PublicBranchAsync(host);
        var fan = await FanAsync(shop.BranchId);
        fan["publish"] = true;
        var offer = await CreatedOfferAsync(host, shop.Owner.Token, fan);
        await ReportedAsync(host, shop.BranchId, "WRONG_STOCK", offerId: offer.GetProperty("id").GetGuid());
        await TransitionedAsync(host, shop.Owner.Token, offer, "pause"); // to put it right, it is no longer public

        var report = Assert.Single(await ShopReportsAsync(host, shop.Owner.Token, shop.BusinessId));

        Assert.Equal("Havells ceiling fan", report.GetProperty("offer").GetProperty("title").GetString());
    }

    [Fact]
    public async Task Only_who_may_edit_a_branch_sees_and_answers_its_reports()
    {
        await using var host = Host();
        var (shop, sibling) = await ManagedPairAsync(host);
        await MakePublicAsync(shop.BusinessId, shop.BranchId);
        await MakePublicAsync(shop.BusinessId, sibling);
        await ReportedAsync(host, shop.BranchId);
        await ReportedAsync(host, sibling);
        var manager = await RoleAsync(host, shop, "BRANCH_MANAGER", sibling);
        var editor = await RoleAsync(host, shop, "CATALOG_EDITOR", shop.BranchId);
        var stranger = await host.SignInAsync();
        var caseId = await CaseOfAsync(shop.BranchId);

        Assert.Equal(2, (await ShopReportsAsync(host, shop.Owner.Token, shop.BusinessId)).Count);
        Assert.Equal(sibling, Assert.Single(await ShopReportsAsync(host, manager, shop.BusinessId))
            .GetProperty("branchId").GetGuid());
        foreach (var other in new[] { editor, stranger })
            Assert.Empty(await ShopReportsAsync(host, other, shop.BusinessId));
        foreach (var other in new[] { manager, editor, stranger })
            Assert.Equal(HttpStatusCode.NotFound, (await AnswerAsync(host, other, caseId, "RIGHT")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await host.Auth.Client.GetAsync($"{ShopPath}?businessId={shop.BusinessId}")).StatusCode);
    }

    [Theory]
    [InlineData("FIXED", "SHOP_FIXED")]
    [InlineData("RIGHT", "SHOP_SAYS_RIGHT")]
    public async Task An_answer_closes_the_case_and_can_be_given_once(string answer, string outcome)
    {
        await using var host = Host();
        var shop = await PublicBranchAsync(host);
        await ReportedAsync(host, shop.BranchId);
        var caseId = await CaseOfAsync(shop.BranchId);

        await AnsweredAsync(host, shop.Owner.Token, caseId, answer);

        Assert.Equal(outcome, await ScalarAsync<string>(
            "SELECT outcome FROM trust.report_cases WHERE id = @caseId", new { caseId }));
        Assert.Empty(await ShopReportsAsync(host, shop.Owner.Token, shop.BusinessId));
        Assert.Equal(HttpStatusCode.UnprocessableEntity,
            (await AnswerAsync(host, shop.Owner.Token, caseId, answer)).StatusCode);
    }

    [Fact]
    public async Task Three_people_against_its_word_and_it_has_no_second_say()
    {
        await using var host = Host();
        var shop = await PublicBranchAsync(host);
        for (var person = 0; person < 3; person++) await ReportedAsync(host, shop.BranchId);
        var caseId = await CaseOfAsync(shop.BranchId);

        await AnsweredAsync(host, shop.Owner.Token, caseId, "RIGHT");
        var again = await AnswerAsync(host, shop.Owner.Token, caseId, "RIGHT");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, again.StatusCode);
        Assert.Contains("answered already", await again.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal("OPEN", await ScalarAsync<string>(
            "SELECT status FROM trust.report_cases WHERE id = @caseId", new { caseId }));
    }

    [Fact]
    public async Task A_bad_answer_a_stale_one_and_one_about_a_fraud_are_refused()
    {
        await using var host = Host();
        var shop = await PublicBranchAsync(host);
        await ReportedAsync(host, shop.BranchId);
        await ReportedAsync(host, shop.BranchId, Fraud, Words);
        var caseId = await CaseOfAsync(shop.BranchId);
        var owner = shop.Owner.Token;

        Assert.Equal(HttpStatusCode.BadRequest, (await AnswerAsync(host, owner, caseId, "MAYBE")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AnswerAsync(host, owner, caseId, null)).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await AnswerAsync(host, owner, caseId, "RIGHT", ""))
            .StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await AnswerAsync(host, owner, caseId, "RIGHT", "7"))
            .StatusCode);
        // It was never asked about these, and isn't told that they exist.
        Assert.Equal(HttpStatusCode.NotFound,
            (await AnswerAsync(host, owner, await CaseOfAsync(shop.BranchId, Fraud), "RIGHT")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await AnswerAsync(host, owner, Guid.CreateVersion7(), "RIGHT")).StatusCode);
    }

    [Fact]
    public async Task A_suspended_shop_is_asked_nothing_and_answers_nothing()
    {
        await using var host = Host();
        var shop = await PublicBranchAsync(host);
        await ReportedAsync(host, shop.BranchId);

        await SuspendAsync(shop.BusinessId);

        Assert.Empty(await ShopReportsAsync(host, shop.Owner.Token, shop.BusinessId));
        var refused = await AnswerAsync(host, shop.Owner.Token, await CaseOfAsync(shop.BranchId), "FIXED");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Contains("suspended", await refused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    private async Task<string> RoleAsync(ProviderApiTestHost host, OfferBranch shop, string role, Guid branchId)
    {
        var person = await host.SignInAsUserAsync();
        await GrantAsync(person.UserId, role, shop.BusinessIdText, branchId);
        return person.Token;
    }

    private Task AddPhoneAsync(Guid branchId, string value) => ExecuteAsync("""
        INSERT INTO provider.branch_contacts (id, branch_id, kind, value, is_primary, is_public, source)
        VALUES (@id, @branchId, 'PHONE', @value, true, true, 'PROVIDER')
        """, new { id = Guid.CreateVersion7(), branchId, value });
}
