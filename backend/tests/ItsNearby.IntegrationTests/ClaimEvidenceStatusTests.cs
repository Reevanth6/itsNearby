using System.Net;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// DEC-068 (PROV-03.1, security ST-093 S-5): a claimant turned down for suspected fraud never reads which of their
/// documents wasn't believed, on any later state of the claim; staff still do.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ClaimEvidenceStatusTests(PostgresFixture database) : IAsyncLifetime
{
    private static readonly string[] Decided = ["REJECTED", "ACCEPTED"];
    private static readonly string[] Neutral = ["SUBMITTED", "SUBMITTED"];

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
    public async Task Suspected_fraud_never_shows_the_claimant_which_file_was_not_believed()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var claim = await RejectedAsync(steps, "SUSPECTED_FRAUD");

        var rejected = await ClaimantStatusesAsync(steps, claim);
        await host.PostAsync($"/v1/provider/claims/{claim.ClaimId}/appeals", claim.ClaimantToken,
            new { reason = "These documents are genuine; please look at them again." });
        var appealed = await ClaimantStatusesAsync(steps, claim);
        var reviewer = await steps.AdminAsync();
        var denied = await steps.DecideAsync(reviewer.Token, claim,
            new { decision = "DENY", reasonCode = "NO_NEW_EVIDENCE", note = "Nothing new was sent." });
        // The denial's reason replaced the claim's own, so only the history still says suspected fraud.
        var afterDenial = await ClaimantStatusesAsync(steps, claim);
        var staff = await steps.JsonAsync(reviewer.Token, steps.CasePath(claim));

        Assert.Equal(HttpStatusCode.OK, denied.StatusCode);
        Assert.Equal("NO_NEW_EVIDENCE", await steps.ScalarAsync<string>(
            "SELECT decision_reason_code FROM provider.claims WHERE id = @ClaimId", claim));
        Assert.Equal(Neutral, rejected);
        Assert.Equal(Neutral, appealed);
        Assert.Equal(Neutral, afterDenial);
        Assert.Equal(Decided, StatusesOf(staff, claim));
    }

    [Fact]
    public async Task Another_reason_shows_the_claimant_each_file_s_status()
    {
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        await RejectedAsync(steps, "SUSPECTED_FRAUD"); // another claimant's rejection changes nothing here
        var claim = await RejectedAsync(steps, "MISMATCH");

        Assert.Equal(Decided, await ClaimantStatusesAsync(steps, claim));
    }

    private static async Task<SubmittedClaim> RejectedAsync(VerificationSteps steps, string reasonCode)
    {
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var response = await steps.DecideAsync((await steps.AdminAsync()).Token, claim, new
        {
            decision = "REJECT",
            reasonCode,
            note = "We couldn't confirm the documents.",
            evidenceDecisions = claim.EvidenceIds.Zip(Decided, (evidenceId, status) => new { evidenceId, status })
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return claim;
    }

    private static async Task<string[]> ClaimantStatusesAsync(VerificationSteps steps, SubmittedClaim claim) =>
        StatusesOf(await steps.JsonAsync(claim.ClaimantToken, $"/v1/provider/claims/{claim.ClaimId}"), claim);

    /// <summary>The statuses of the claim's submitted files, in the order they were decided.</summary>
    private static string[] StatusesOf(System.Text.Json.JsonElement read, SubmittedClaim claim)
    {
        var statuses = read.GetProperty("evidence").EnumerateArray()
            .ToDictionary(item => item.GetProperty("id").GetGuid(), item => item.GetProperty("status").GetString()!);
        return claim.EvidenceIds.Select(id => statuses[id]).ToArray();
    }
}
