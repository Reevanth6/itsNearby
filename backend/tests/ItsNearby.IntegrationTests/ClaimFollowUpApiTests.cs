using System.Net;
using System.Text.Json;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-050 slice 3a: after a decision, the claimant answers an information request (API-40.22), appeals a rejection
/// (API-40.23, PROV-03.2, AC-PROV-03), or the request expires unanswered (SM-02). The moderator's side is ST-052, so
/// these tests set a decision directly.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ClaimFollowUpApiTests(PostgresFixture database) : IAsyncLifetime
{
    private const string Reason = "My shop has traded here since 2019; the licence shows it.";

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
    public async Task An_answered_information_request_goes_back_to_review()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var (claimId, evidenceId) = await SubmittedClaimAsync(host, claimant);
        await DecideAsync(claimId, "INFO_REQUESTED", "Please send a clearer licence.",
            caseStatus: "WAITING_ON_CLAIMANT");
        var asked = await ReadAsync(host, claimant, claimId);

        var response = await host.PostAsync($"/v1/provider/claims/{claimId}/respond", claimant,
            new { note = "  Clearer copy attached.  ", evidenceIds = new[] { evidenceId } });

        Assert.Equal("Please send a clearer licence.", asked.GetProperty("infoRequested").GetString());
        // ST-053 §28.4 (UX U36): the request expires 14 days after it was made (ClaimExpiryJob), and says so.
        Assert.InRange(asked.GetProperty("respondBy").GetDateTimeOffset() - DateTimeOffset.UtcNow,
            TimeSpan.FromDays(14) - TimeSpan.FromMinutes(1), TimeSpan.FromDays(14) + TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var claim = await ProviderApiTestHost.JsonAsync(response);
        Assert.Equal("IN_REVIEW", claim.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, claim.GetProperty("infoRequested").ValueKind);
        Assert.Equal(JsonValueKind.Null, claim.GetProperty("respondBy").ValueKind);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Equal("Clearer copy attached.", await connection.ExecuteScalarAsync<string>(
            "SELECT note FROM provider.claim_responses WHERE claim_id = @id", new { id = Guid.Parse(claimId) }));
        Assert.Equal("OPEN", await connection.ExecuteScalarAsync<string>(
            "SELECT status FROM provider.verification_cases WHERE claim_id = @id", new { id = Guid.Parse(claimId) }));
        // ST-090: each of the claimant's moves, and the evidence, audited as theirs.
        Assert.Equal(
            ["CLAIM_CREATED OWNERSHIP USER", "CLAIM_SUBMITTED OWNERSHIP USER", "CLAIM_RESPONDED OWNERSHIP USER"],
            await TestAudit.RowsAboutAsync(database.DataSource, claimId));
        Assert.Equal(["EVIDENCE_ATTACHED OWNERSHIP USER"],
            await TestAudit.RowsAboutAsync(database.DataSource, evidenceId));
    }

    [Fact]
    public async Task A_response_is_refused_when_it_does_not_fit()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var stranger = await host.SignInAsync();
        var (claimId, evidenceId) = await SubmittedClaimAsync(host, claimant);
        var path = $"/v1/provider/claims/{claimId}/respond";

        var notAsked = await host.PostAsync(path, claimant, new { note = "Here it is." });
        await DecideAsync(claimId, "INFO_REQUESTED", "More, please.");
        var empty = await host.PostAsync(path, claimant, new { note = "   " });
        var missing = await host.PostAsync(path, claimant, new { });
        var tooLong = await host.PostAsync(path, claimant, new { note = new string('a', 1001) });
        var tooMany = await host.PostAsync(path, claimant,
            new { note = "Here.", evidenceIds = Enumerable.Range(0, 6).Select(_ => Guid.NewGuid()) });
        var foreign = await host.PostAsync(path, claimant,
            new { note = "Here.", evidenceIds = new[] { Guid.NewGuid() } });
        var otherUser = await host.PostAsync(path, stranger,
            new { note = "Here.", evidenceIds = new[] { evidenceId } });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, notAsked.StatusCode);
        Assert.All([empty, missing, tooLong, tooMany, foreign],
            answer => Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode));
        Assert.Equal(HttpStatusCode.NotFound, otherUser.StatusCode); // API-04.2: not the claimant's claim
    }

    [Fact]
    public async Task A_claim_on_a_suspended_business_can_still_be_appealed()
    {
        // J04: every provider write is refused while a business is suspended, except an appeal.
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var (claimId, _) = await SubmittedClaimAsync(host, claimant);
        await DecideAsync(claimId, "REJECTED", "The licence names another shop.");
        await SuspendBusinessOfAsync(claimId);

        var appeal = await host.PostAsync($"/v1/provider/claims/{claimId}/appeals", claimant, new { reason = Reason });

        Assert.Equal(HttpStatusCode.Created, appeal.StatusCode);
    }

    [Fact]
    public async Task A_claim_on_a_suspended_business_can_still_be_answered_and_withdrawn()
    {
        // ST-081 design §4.1: a claim already open goes on.
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var (claimId, _) = await SubmittedClaimAsync(host, claimant);
        await DecideAsync(claimId, "INFO_REQUESTED", "More, please.", caseStatus: "WAITING_ON_CLAIMANT");
        await SuspendBusinessOfAsync(claimId);

        var answer = await host.PostAsync($"/v1/provider/claims/{claimId}/respond", claimant, new { note = "Here." });
        var withdrawal = await host.PostAsync($"/v1/provider/claims/{claimId}/withdraw", claimant);

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK), (answer.StatusCode, withdrawal.StatusCode));
    }

    /// <summary>The seeded business is written afresh for each test (InitializeAsync).</summary>
    private async Task SuspendBusinessOfAsync(string claimId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            UPDATE provider.businesses SET operational_status = 'SUSPENDED', suspended_from_status = 'ACTIVE'
            WHERE id = (SELECT business_id FROM provider.claims WHERE id = @claimId::uuid)
            """, new { claimId });
    }

    [Fact]
    public async Task A_rejected_claim_is_appealed_once_into_the_appeal_queue()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var (claimId, _) = await SubmittedClaimAsync(host, claimant);
        await DecideAsync(claimId, "REJECTED", "The licence names another shop.");
        var rejected = await ReadAsync(host, claimant, claimId);

        var appeal = await host.PostAsync($"/v1/provider/claims/{claimId}/appeals", claimant, new { reason = Reason });
        var again = await host.PostAsync($"/v1/provider/claims/{claimId}/appeals", claimant, new { reason = Reason });
        await DecideAsync(claimId, "REJECTED", "Still another shop.", decidedAgo: TimeSpan.FromMinutes(5));
        var afterAppeal = await host.PostAsync($"/v1/provider/claims/{claimId}/appeals", claimant,
            new { reason = Reason });
        var closed = await ReadAsync(host, claimant, claimId);

        Assert.True(rejected.GetProperty("appealable").GetBoolean());
        // ST-053 §28.4 (UX U30, U36): the last day to appeal while it is open, and why it closed once it has.
        Assert.InRange(rejected.GetProperty("appealBy").GetDateTimeOffset() - DateTimeOffset.UtcNow,
            TimeSpan.FromDays(30) - TimeSpan.FromMinutes(1), TimeSpan.FromDays(30) + TimeSpan.FromMinutes(1));
        Assert.Equal(JsonValueKind.Null, rejected.GetProperty("appealClosedReason").ValueKind);
        Assert.Equal(("APPEALED", JsonValueKind.Null), (closed.GetProperty("appealClosedReason").GetString(),
            closed.GetProperty("appealBy").ValueKind));
        Assert.Equal(HttpStatusCode.Created, appeal.StatusCode);
        var claim = await ProviderApiTestHost.JsonAsync(appeal);
        Assert.Equal("APPEALED", claim.GetProperty("status").GetString());
        Assert.False(claim.GetProperty("appealable").GetBoolean());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, again.StatusCode);
        Assert.Equal("appeal_not_allowed", await AuthTestHost.ErrorCodeOf(afterAppeal)); // PROV-03.2: once
        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Equal(("APPEAL", "OPEN"), await connection.QuerySingleAsync<(string, string)>(
            "SELECT queue, status FROM provider.verification_cases WHERE claim_id = @id",
            new { id = Guid.Parse(claimId) }));
        Assert.Single(await TestAudit.RowsAboutAsync(database.DataSource, claimId),
            "CLAIM_APPEALED OWNERSHIP USER");
    }

    [Fact]
    public async Task An_appeal_is_refused_outside_its_rules()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var (claimId, _) = await SubmittedClaimAsync(host, claimant);
        var path = $"/v1/provider/claims/{claimId}/appeals";

        var notRejected = await host.PostAsync(path, claimant, new { reason = Reason });
        var submitted = await ReadAsync(host, claimant, claimId);
        await DecideAsync(claimId, "REJECTED", "No.", decidedAgo: TimeSpan.FromDays(31));
        var late = await host.PostAsync(path, claimant, new { reason = Reason });
        var lateRead = await ReadAsync(host, claimant, claimId);
        var shortReason = await host.PostAsync(path, claimant, new { reason = "too short" });
        var noReason = await host.PostAsync(path, claimant, new { });
        var stranger = await host.PostAsync(path, await host.SignInAsync(), new { reason = Reason });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, notRejected.StatusCode);
        Assert.Equal(JsonValueKind.Null, submitted.GetProperty("appealClosedReason").ValueKind); // not rejected
        Assert.Equal("appeal_not_allowed", await AuthTestHost.ErrorCodeOf(late));
        Assert.Equal("WINDOW_PASSED", lateRead.GetProperty("appealClosedReason").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, shortReason.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, stranger.StatusCode);
    }

    [Fact]
    public async Task A_rejected_claim_on_a_business_verified_since_says_so()
    {
        // ST-053 §28.4 (UX U30): once another claim has won, taking it over is a transfer (D038), not an appeal.
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var (claimId, _) = await SubmittedClaimAsync(host, claimant);
        await DecideAsync(claimId, "REJECTED", "The licence names another shop.");
        var businessId = (await ReadAsync(host, claimant, claimId)).GetProperty("target").GetProperty("businessId")
            .GetGuid();
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(
            "UPDATE provider.businesses SET verification_status = 'VERIFIED' WHERE id = @businessId",
            new { businessId });

        var claim = await ReadAsync(host, claimant, claimId);

        Assert.Equal((false, "BUSINESS_VERIFIED"), (claim.GetProperty("appealable").GetBoolean(),
            claim.GetProperty("appealClosedReason").GetString()));
    }

    [Fact]
    public async Task The_claims_list_says_appealable_as_the_claims_read_does()
    {
        // ST-053 slice c (UX U61): home lists a rejection only while it can be appealed, from API-40.21's summary.
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var (claimId, _) = await SubmittedClaimAsync(host, claimant);
        var submitted = await ListedAppealableAsync(host, claimant, claimId);
        await DecideAsync(claimId, "REJECTED", "The licence names another shop.");
        var rejected = await ListedAppealableAsync(host, claimant, claimId);
        await host.PostAsync($"/v1/provider/claims/{claimId}/appeals", claimant, new { reason = Reason });
        await DecideAsync(claimId, "REJECTED", "Still another shop.", decidedAgo: TimeSpan.FromMinutes(5));
        var denied = await ListedAppealableAsync(host, claimant, claimId);

        Assert.Equal((false, true, false), (submitted, rejected, denied));
        Assert.Equal(denied, (await ReadAsync(host, claimant, claimId)).GetProperty("appealable").GetBoolean());
    }

    [Fact]
    public async Task The_claims_list_is_not_appealable_once_the_window_has_passed()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var (claimId, _) = await SubmittedClaimAsync(host, claimant);
        await DecideAsync(claimId, "REJECTED", "The licence names another shop.", decidedAgo: TimeSpan.FromDays(31));

        Assert.False(await ListedAppealableAsync(host, claimant, claimId));
    }

    private static async Task<bool> ListedAppealableAsync(ProviderApiTestHost host, string caller, string claimId)
    {
        var page = await ProviderApiTestHost.JsonAsync(
            await host.SendAsync(HttpMethod.Get, "/v1/provider/claims", caller));
        return page.GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("id").GetString() == claimId).GetProperty("appealable").GetBoolean();
    }

    [Fact]
    public async Task An_appeal_counts_toward_the_open_claim_limit()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var (claimId, _) = await SubmittedClaimAsync(host, claimant);
        await DecideAsync(claimId, "REJECTED", "No.");
        Assert.Equal(HttpStatusCode.Created, (await host.ClaimAsync(claimant, ClosedBusiness, "RECLAIM_UNMANAGED"))
            .StatusCode);

        var appeal = await host.PostAsync($"/v1/provider/claims/{claimId}/appeals", claimant, new { reason = Reason });

        Assert.Equal(HttpStatusCode.Conflict, appeal.StatusCode);
        Assert.Equal("claim_already_open", await AuthTestHost.ErrorCodeOf(appeal)); // PROV-01.3
    }

    [Fact]
    public async Task Two_appeals_at_once_make_one_appeal()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var (claimId, _) = await SubmittedClaimAsync(host, claimant);
        await DecideAsync(claimId, "REJECTED", "No.");
        await using var gate = await database.DataSource.OpenConnectionAsync();
        await using var held = await gate.BeginTransactionAsync();
        await gate.ExecuteAsync("SELECT 1 FROM provider.claims WHERE id = @id FOR UPDATE",
            new { id = Guid.Parse(claimId) }, held);

        // CS-48: both appeals wait (on the claim row, or on the claimant lock behind it); then the first wins.
        var appeals = Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            host.PostAsync($"/v1/provider/claims/{claimId}/appeals", claimant, new { reason = Reason })));
        Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(database.DataSource, gate.ProcessID, waiting: 2));
        await held.RollbackAsync();
        var answers = await appeals;

        Assert.Equal([HttpStatusCode.Created, HttpStatusCode.UnprocessableEntity],
            answers.Select(answer => answer.StatusCode).Order());
        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM provider.claim_appeals WHERE claim_id = @id", new { id = Guid.Parse(claimId) }));
    }

    [Fact]
    public async Task The_last_day_to_reply_is_the_claimants_to_its_end_in_India()
    {
        // BUG-046: the page says "Reply by 18 Mar"; the request ran out at the hour it was made.
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var (today, _) = await SubmittedClaimAsync(host, claimant);
        var (yesterday, _) = await SubmittedClaimAsync(host, await host.SignInAsync());
        await DecideAsync(today, "INFO_REQUESTED", "More.", ClaimSteps.WindowBegan(14, isOver: false));
        await DecideAsync(yesterday, "INFO_REQUESTED", "More.", ClaimSteps.WindowBegan(14, isOver: true));

        await RunExpiryAsync();
        var reply = await host.PostAsync($"/v1/provider/claims/{today}/respond", claimant, new { note = "Here." });

        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Equal("EXPIRED", await StatusOfAsync(connection, yesterday));
        Assert.Equal(HttpStatusCode.OK, reply.StatusCode);
    }

    [Theory]
    [InlineData(false, "Created")]
    [InlineData(true, "UnprocessableEntity")]
    public async Task The_last_day_to_appeal_is_the_claimants_to_its_end_in_India(bool isOver, string answer)
    {
        // BUG-046: the page says "You can appeal until 3 Apr"; the window closed at the hour of the decision.
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var (claimId, _) = await SubmittedClaimAsync(host, claimant);
        await DecideAsync(claimId, "REJECTED", "No.", ClaimSteps.WindowBegan(30, isOver));

        var read = await ReadAsync(host, claimant, claimId);
        var appeal = await host.PostAsync($"/v1/provider/claims/{claimId}/appeals", claimant, new { reason = Reason });

        Assert.Equal(!isOver, read.GetProperty("appealable").GetBoolean());
        Assert.Equal(isOver ? "WINDOW_PASSED" : null, read.GetProperty("appealClosedReason").GetString());
        Assert.Equal(answer, appeal.StatusCode.ToString());
    }

    [Fact]
    public async Task An_unanswered_information_request_expires_after_its_window()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var (staleClaim, _) = await SubmittedClaimAsync(host, claimant);
        var (freshClaim, _) = await SubmittedClaimAsync(host, await host.SignInAsync());
        await DecideAsync(staleClaim, "INFO_REQUESTED", "More.", decidedAgo: TimeSpan.FromDays(15),
            caseStatus: "WAITING_ON_CLAIMANT");
        await DecideAsync(freshClaim, "INFO_REQUESTED", "More.", decidedAgo: TimeSpan.FromDays(13));

        await RunExpiryAsync();

        await using var connection = await database.DataSource.OpenConnectionAsync();
        Assert.Equal("EXPIRED", await StatusOfAsync(connection, staleClaim));
        Assert.Equal("INFO_REQUESTED", await StatusOfAsync(connection, freshClaim));
        Assert.Equal("NO_RESPONSE", await connection.ExecuteScalarAsync<string>(
            "SELECT reason_code FROM provider.claim_status_history WHERE claim_id = @id AND to_status = 'EXPIRED'",
            new { id = Guid.Parse(staleClaim) }));
        Assert.Equal("CLOSED", await connection.ExecuteScalarAsync<string>(
            "SELECT status FROM provider.verification_cases WHERE claim_id = @id",
            new { id = Guid.Parse(staleClaim) }));
        Assert.Equal("CLAIM_EXPIRED OWNERSHIP SYSTEM",
            (await TestAudit.RowsAboutAsync(database.DataSource, staleClaim))[^1]);
        Assert.DoesNotContain("CLAIM_EXPIRED OWNERSHIP SYSTEM",
            await TestAudit.RowsAboutAsync(database.DataSource, freshClaim));
    }

    [Fact]
    public void The_worker_runs_the_expiry_hourly_and_refuses_a_bad_window()
    {
        var services = new ServiceCollection();
        ProviderModule.RegisterJobs(services, new ConfigurationBuilder().Build());
        var provider = services.BuildServiceProvider();
        static IConfiguration Bad(string setting) => new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [$"Provider:Claims:{setting}"] = "0" }).Build();

        Assert.Contains(provider.GetServices<RecurringJob>(), job => job == ClaimExpiryJob.Schedule);
        Assert.Contains(services, service => service.ImplementationType == typeof(ClaimExpiryJob));
        Assert.All(["DecisionBusinessDays", "AppealWindowDays", "InfoRequestDays"], setting =>
            Assert.Throws<InvalidOperationException>(() => ClaimReviewOptions.From(Bad(setting))));
    }

    private async Task RunExpiryAsync()
    {
        var job = new ClaimExpiryJob(new UuidV7Generator(), new ClaimReviewOptions(), TestAudit.Log);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await job.HandleAsync(new JobExecution(Guid.CreateVersion7(), job.JobType, "{}", 1, null, connection,
            transaction), CancellationToken.None);
        await transaction.CommitAsync();
    }

    private Task DecideAsync(string claimId, string status, string note, TimeSpan? decidedAgo = null,
        string caseStatus = "OPEN") =>
        ClaimSteps.DecideAsync(database, claimId, status, note, decidedAgo, caseStatus);

    private static Task<string?> StatusOfAsync(Npgsql.NpgsqlConnection connection, string claimId) =>
        connection.ExecuteScalarAsync<string>("SELECT status FROM provider.claims WHERE id = @id",
            new { id = Guid.Parse(claimId) });

    private static async Task<JsonElement> ReadAsync(ProviderApiTestHost host, string claimant, string claimId) =>
        await ProviderApiTestHost.JsonAsync(
            await host.SendAsync(HttpMethod.Get, $"/v1/provider/claims/{claimId}", claimant));

    private Task<(string ClaimId, string EvidenceId)> SubmittedClaimAsync(ProviderApiTestHost host,
        string claimant) => ClaimSteps.SubmittedClaimAsync(host, database, claimant);
}
