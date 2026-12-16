using System.Net;
using System.Text.Json;
using Dapper;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-052 slice 1: the staff queue, the case and assignment (API-90.1–90.3, AD-01..03, SM-02 "assign", OPS-01;
/// design §2–§4). "Closed Plumbing" is a published, unmanaged listing anyone may reclaim.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class VerificationQueueTests(PostgresFixture database) : IAsyncLifetime
{
    public async Task InitializeAsync()
    {
        await WriteAsync(database.DataSource);
        await EvidenceFiles.DeleteAllAsync(database);
    }

    public async Task DisposeAsync()
    {
        await DeleteAsync(database.DataSource);
        await EvidenceFiles.DeleteAllAsync(database);
    }

    [Fact]
    public async Task Only_staff_with_a_verified_factor_reach_the_queue()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var customer = await host.SignInAsync();
        var unverified = await steps.StaffAsync(isVerified: false);

        // Every route of the group, with ids that exist nowhere: the policy refuses before any lookup (sign-off).
        var anyCase = Guid.NewGuid();
        var anyEvidence = Guid.NewGuid();
        (HttpMethod Method, string Path)[] routes =
        [
            (HttpMethod.Get, VerificationSteps.Cases),
            (HttpMethod.Get, "/v1/admin/verification/summary"),
            (HttpMethod.Get, $"{VerificationSteps.Cases}/{anyCase}"),
            (HttpMethod.Post, $"/v1/admin/verification/{anyCase}/assign"),
            (HttpMethod.Post, $"/v1/admin/verification/{anyCase}/decision"),
            (HttpMethod.Post, $"{VerificationSteps.Cases}/{anyCase}/evidence/{anyEvidence}/view"),
            (HttpMethod.Get, $"{VerificationSteps.Cases}/{anyCase}/evidence/{anyEvidence}/content"),
        ];

        foreach (var (method, path) in routes)
        {
            // A POST carries a JSON body: without one it matches no route (404) and never meets the policy.
            var body = method == HttpMethod.Post ? new { } : null;
            var asCustomer = await host.SendAsync(method, path, customer, body);
            var asUnverified = await host.SendAsync(method, path, unverified.Token, body);

            Assert.True(asCustomer.StatusCode == HttpStatusCode.Forbidden, $"customer: {method} {path}");
            Assert.True(asUnverified.StatusCode == HttpStatusCode.Forbidden, $"unverified staff: {method} {path}");
        }
    }

    [Fact]
    public async Task A_submitted_claim_waits_in_the_queue_without_the_claimants_phone()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var submitted = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();

        var response = await host.SendAsync(HttpMethod.Get, $"{VerificationSteps.Cases}?queue=HIGH_RISK",
            moderator.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(submitted.ClaimantPhone, body);
        Assert.DoesNotContain("XXXXXX", body);
        var item = VerificationSteps.ItemOf(JsonDocument.Parse(body).RootElement, submitted.CaseId);
        Assert.Equal("OPEN", item.GetProperty("status").GetString());
        Assert.Equal("ON_TRACK", item.GetProperty("slaState").GetString());
        Assert.Equal("Closed Plumbing", item.GetProperty("businessName").GetString());
        Assert.Equal(2, item.GetProperty("evidenceCount").GetInt32());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("assignee").ValueKind);
    }

    [Fact]
    public async Task The_queue_pages_by_due_date_and_refuses_unknown_filters()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var first = await steps.SubmittedClaimAsync();
        var second = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        await steps.SetDueAsync(first.CaseId, host.Auth.Clock.UtcNow.AddDays(-10));
        await steps.SetDueAsync(second.CaseId, host.Auth.Clock.UtcNow.AddDays(-9));

        var page = await steps.JsonAsync(moderator.Token, $"{VerificationSteps.Cases}?limit=1");
        var next = await steps.JsonAsync(moderator.Token,
            $"{VerificationSteps.Cases}?limit=1&cursor={page.GetProperty("nextCursor").GetString()}");
        var open = await steps.JsonAsync(moderator.Token, $"{VerificationSteps.Cases}?status=OPEN&assignee=none");
        var mine = await steps.JsonAsync(moderator.Token, $"{VerificationSteps.Cases}?assignee=me");
        var refused = new List<string?>();
        foreach (var query in new[]
                 {
                     "queue=OTHER", "status=OTHER", "assignee=them", "cursor=x", "cursor=abc_def",
                     $"cursor=3155378976000000001_{first.CaseId}", "cursor=1_x"
                 })
            refused.Add(await AuthTestHost.ErrorCodeOf(
                await host.SendAsync(HttpMethod.Get, $"{VerificationSteps.Cases}?{query}", moderator.Token)));

        Assert.Equal(first.CaseId, page.GetProperty("items")[0].GetProperty("caseId").GetGuid());
        Assert.Equal("BREACHED", page.GetProperty("items")[0].GetProperty("slaState").GetString());
        Assert.Equal(second.CaseId, next.GetProperty("items")[0].GetProperty("caseId").GetGuid());
        Assert.Equal(first.CaseId, VerificationSteps.ItemOf(open, first.CaseId).GetProperty("caseId").GetGuid());
        Assert.Empty(mine.GetProperty("items").EnumerateArray());
        Assert.Equal(["validation_failed", "validation_failed", "validation_failed", "invalid_cursor",
            "invalid_cursor", "invalid_cursor", "invalid_cursor"], refused);
    }

    [Fact]
    public async Task The_summary_counts_open_cases_by_due_state()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var moderator = await steps.StaffAsync();
        var before = VerificationSteps.StandardCounts(
            await steps.JsonAsync(moderator.Token, VerificationSteps.Summary));
        var submitted = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        await steps.SetDueAsync(submitted.CaseId, host.Auth.Clock.UtcNow.AddHours(5));

        var after = VerificationSteps.StandardCounts(
            await steps.JsonAsync(moderator.Token, VerificationSteps.Summary));

        Assert.Equal(before.DueSoon + 1, after.DueSoon);
        Assert.Equal(before.Unassigned + 1, after.Unassigned);
    }

    [Fact]
    public async Task Assigning_a_case_moves_its_claim_into_review_and_is_audited()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var submitted = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();

        var response = await host.PostAsync($"/v1/admin/verification/{submitted.CaseId}/assign", moderator.Token,
            new { });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var assigned = await ProviderApiTestHost.JsonAsync(response);
        Assert.Equal("ASSIGNED", assigned.GetProperty("status").GetString());
        Assert.True(assigned.GetProperty("assignee").GetProperty("isMe").GetBoolean());
        Assert.Equal("IN_REVIEW", await steps.ClaimStatusAsync(submitted.ClaimId));
        var audit = await steps.AuditAsync("CASE_ASSIGNED", submitted.ClaimId);
        Assert.Equal(moderator.UserId, audit.ActorId);
        Assert.Contains("\"to\": \"IN_REVIEW\"", audit.Diff);
    }

    [Fact]
    public async Task A_case_in_review_can_be_handed_to_a_colleague_without_moving_its_claim_again()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var submitted = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        var colleague = await steps.StaffAsync();
        var path = $"/v1/admin/verification/{submitted.CaseId}/assign";
        await host.PostAsync(path, moderator.Token, new { });

        var handed = await host.PostAsync(path, moderator.Token, new { assigneeId = colleague.UserId });
        var colleaguesQueue = await steps.JsonAsync(colleague.Token, $"{VerificationSteps.Cases}?assignee=me");
        var everyone = await steps.JsonAsync(moderator.Token, $"{VerificationSteps.Cases}?assignee=any");
        var shown = await steps.JsonAsync(colleague.Token, steps.CasePath(submitted));

        Assert.Equal(HttpStatusCode.OK, handed.StatusCode);
        Assert.False((await ProviderApiTestHost.JsonAsync(handed)).GetProperty("assignee").GetProperty("isMe")
            .GetBoolean());
        Assert.Equal(submitted.CaseId, VerificationSteps.ItemOf(colleaguesQueue, submitted.CaseId)
            .GetProperty("caseId").GetGuid());
        VerificationSteps.ItemOf(everyone, submitted.CaseId);
        Assert.True(shown.GetProperty("case").GetProperty("assignee").GetProperty("isMe").GetBoolean());
        Assert.Equal("IN_REVIEW", await steps.ClaimStatusAsync(submitted.ClaimId));
        Assert.Contains("\"from\": \"IN_REVIEW\"",
            (await steps.AuditAsync("CASE_ASSIGNED", submitted.ClaimId)).Diff);
    }

    [Fact]
    public async Task A_case_is_assigned_only_to_staff_and_never_to_or_by_its_claimant()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var submitted = await steps.SubmittedClaimAsync(asStaff: true);
        var moderator = await steps.StaffAsync();
        var customer = await steps.NewUserIdAsync();
        var path = $"/v1/admin/verification/{submitted.CaseId}/assign";

        var toCustomer = await host.PostAsync(path, moderator.Token, new { assigneeId = customer });
        var toClaimant = await host.PostAsync(path, moderator.Token, new { assigneeId = submitted.ClaimantId });
        var byClaimant = await host.PostAsync(path, submitted.ClaimantToken, new { });
        var missing = await host.PostAsync($"/v1/admin/verification/{Guid.NewGuid()}/assign", moderator.Token,
            new { });

        Assert.Equal("assignee_not_staff", await AuthTestHost.ErrorCodeOf(toCustomer));
        Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(toClaimant));
        Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(byClaimant));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("SUBMITTED", await steps.ClaimStatusAsync(submitted.ClaimId));
    }

    [Fact]
    public async Task Assign_waits_for_a_withdraw_holding_the_claim_and_then_refuses_without_a_deadlock()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var submitted = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        await using var withdraw = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await withdraw.BeginTransactionAsync();
        // The withdraw path's order: the claim row, then its case (design §8).
        await withdraw.ExecuteAsync("SELECT 1 FROM provider.claims WHERE id = @ClaimId FOR UPDATE",
            new { submitted.ClaimId }, transaction);

        var assign = host.PostAsync($"/v1/admin/verification/{submitted.CaseId}/assign", moderator.Token, new { });
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(database.DataSource, withdraw.ProcessID));
        await withdraw.ExecuteAsync("""
            UPDATE provider.verification_cases SET status = 'CLOSED' WHERE id = @CaseId;
            UPDATE provider.claims SET status = 'WITHDRAWN' WHERE id = @ClaimId;
            """, new { submitted.CaseId, submitted.ClaimId }, transaction);
        await transaction.CommitAsync();
        var response = await assign;

        Assert.Equal("invalid_state_transition", await AuthTestHost.ErrorCodeOf(response));
        Assert.Equal("WITHDRAWN", await steps.ClaimStatusAsync(submitted.ClaimId));
    }

    [Fact]
    public async Task A_decided_case_cannot_be_assigned()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var submitted = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        await steps.SetCaseStatusAsync(submitted.CaseId, "DECIDED");
        await steps.AddResponseAndAppealAsync(submitted);

        var response = await host.PostAsync($"/v1/admin/verification/{submitted.CaseId}/assign", moderator.Token,
            new { });

        var shown = await steps.JsonAsync(moderator.Token, steps.CasePath(submitted));

        Assert.Equal("invalid_state_transition", await AuthTestHost.ErrorCodeOf(response));
        Assert.Equal("DECIDED", shown.GetProperty("case").GetProperty("status").GetString());
        Assert.Equal("INSUFFICIENT_EVIDENCE",
            shown.GetProperty("claim").GetProperty("decisionReasonCode").GetString());
        Assert.NotEqual(JsonValueKind.Null, shown.GetProperty("claim").GetProperty("decidedAt").ValueKind);
        var history = shown.GetProperty("history");
        Assert.Equal("Here is the licence you asked for.",
            Assert.Single(history.GetProperty("responses").EnumerateArray()).GetProperty("note").GetString());
        Assert.Equal("OPEN", Assert.Single(history.GetProperty("appeals").EnumerateArray())
            .GetProperty("status").GetString());
    }

    [Fact]
    public async Task The_case_shows_the_claim_its_evidence_history_and_risk_signals_but_no_reference()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var submitted = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();

        var response = await host.SendAsync(HttpMethod.Get, steps.CasePath(submitted), moderator.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain(VerificationSteps.Gstin, body);
        var shown = JsonDocument.Parse(body).RootElement;
        Assert.Equal(submitted.ClaimId, shown.GetProperty("claim").GetProperty("id").GetGuid());
        Assert.EndsWith(submitted.ClaimantPhone[^4..],
            shown.GetProperty("claimant").GetProperty("maskedPhone").GetString());
        Assert.StartsWith("+91XXXXXX", shown.GetProperty("claimant").GetProperty("maskedPhone").GetString());
        Assert.Equal(2, shown.GetProperty("evidence").GetArrayLength());
        Assert.Equal(["DRAFT", "SUBMITTED"], shown.GetProperty("history").GetProperty("moves").EnumerateArray()
            .Select(move => move.GetProperty("to").GetString()));
        Assert.Equal(["NEW_ACCOUNT", "NO_PHONE_MATCH"],
            shown.GetProperty("riskSignals").EnumerateArray().Select(signal => signal.GetString()));
    }

    [Fact]
    public async Task A_claimants_own_draft_shows_as_such_with_the_other_claims_and_conflicts()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var draft = await steps.SubmittedDraftClaimAsync();
        var rival = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        await steps.RejectEarlierClaimOfAsync(draft.ClaimantId);

        var shown = await steps.JsonAsync(moderator.Token, steps.CasePath(draft));
        var rivalCase = await steps.JsonAsync(moderator.Token, steps.CasePath(rival));

        Assert.True(shown.GetProperty("business").GetProperty("isClaimantsDraft").GetBoolean());
        Assert.Contains("DRAFT_CREATED_JUST_BEFORE_SUBMIT", shown.GetProperty("riskSignals").EnumerateArray()
            .Select(signal => signal.GetString()));
        Assert.Contains("DUPLICATE_DISMISSED", shown.GetProperty("riskSignals").EnumerateArray()
            .Select(signal => signal.GetString()));
        Assert.Contains("EARLIER_REJECTION", shown.GetProperty("riskSignals").EnumerateArray()
            .Select(signal => signal.GetString()));
        Assert.Equal(1, shown.GetProperty("claimant").GetProperty("otherClaims").GetArrayLength());
        Assert.Equal(0, rivalCase.GetProperty("conflicts").GetArrayLength());
    }

    [Fact]
    public async Task An_old_account_and_draft_with_a_phone_match_raise_no_signal_but_the_dismissed_duplicate()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var draft = await steps.SubmittedDraftClaimAsync();
        var moderator = await steps.StaffAsync();
        await steps.AgeAsync(draft, TimeSpan.FromDays(8));
        await steps.AddPhoneMatchAsync(draft.ClaimId);

        var shown = await steps.JsonAsync(moderator.Token, steps.CasePath(draft));

        Assert.Equal(["DUPLICATE_DISMISSED"],
            shown.GetProperty("riskSignals").EnumerateArray().Select(signal => signal.GetString()));
    }

    [Fact]
    public async Task Claimants_in_one_conflict_group_cannot_open_each_others_case()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var first = await steps.SubmittedClaimAsync(asStaff: true);
        var second = await steps.SubmittedClaimAsync(asStaff: true);
        var moderator = await steps.StaffAsync();

        var ownCase = await host.SendAsync(HttpMethod.Get, steps.CasePath(first), first.ClaimantToken);
        var rivalsCase = await host.SendAsync(HttpMethod.Get, steps.CasePath(second), first.ClaimantToken);
        var shown = await steps.JsonAsync(moderator.Token, steps.CasePath(second));

        Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(ownCase));
        Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(rivalsCase));
        var conflict = Assert.Single(shown.GetProperty("conflicts").EnumerateArray());
        Assert.Equal(first.ClaimId, conflict.GetProperty("claimId").GetGuid());
        Assert.StartsWith("+91XXXXXX", conflict.GetProperty("maskedPhone").GetString());
    }

    [Fact]
    public async Task Staff_holding_a_role_on_the_business_cannot_open_its_case()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var submitted = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        await steps.GrantBusinessRoleAsync(moderator.UserId, Guid.Parse(ClosedBusiness));

        var response = await host.SendAsync(HttpMethod.Get, steps.CasePath(submitted), moderator.Token);
        var missing = await host.SendAsync(HttpMethod.Get, $"{VerificationSteps.Cases}/{Guid.NewGuid()}",
            moderator.Token);

        Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(response));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }
}
