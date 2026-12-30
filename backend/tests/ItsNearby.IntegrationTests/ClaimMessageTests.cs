using System.Net;
using System.Text.Json;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-045 (UX-AD-03, API-40.21, DEC-092 item 1): what staff write to a claimant with any decision is on the claim's
/// page while that decision stands, the claims list says that it is there, and the person's file always has it.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ClaimMessageTests(PostgresFixture database) : DataFileTestBase(database), IAsyncLifetime
{
    private const string Refusal = "The licence names another shop.";
    private const string Upheld = "You are right: the new licence settles it.";
    private const string Denied = "The new licence is for another street.";
    private const string Question = "Please send a photo of the shop's front.";
    private const string Welcome = "Welcome! Please add your Sunday hours.";
    private const string Internal = "Called the shop; the owner sounded unsure.";

    async Task IAsyncLifetime.InitializeAsync()
    {
        await InitializeAsync();
        await WriteAsync(Database.DataSource);
        await EvidenceFiles.DeleteAllAsync(Database);
    }

    async Task IAsyncLifetime.DisposeAsync()
    {
        await DeleteAsync(Database.DataSource);
        await EvidenceFiles.DeleteAllAsync(Database);
        await DisposeAsync();
    }

    [Theory]
    [InlineData(Welcome, Welcome)]
    [InlineData("   ", null)]
    public async Task A_message_with_an_approval_reaches_the_claimant(string written, string? read)
    {
        await using var host = Host();
        var steps = new VerificationSteps(host, Database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var moderator = await steps.StaffAsync();

        await DecidedAsync(steps, moderator, claim, "APPROVE", "DOCUMENTS_VERIFIED", written);

        Assert.Equal(new Message(read, null, read is not null), await MessageAsync(steps, claim));
        var text = await FileTextAsync(host, claim.ClaimantId);
        Assert.Equal([read, null], InFile(text));
        // S-5, DEC-092 item 2: the note between staff stays between staff.
        Assert.DoesNotContain(Internal, text);
    }

    [Fact]
    public async Task Each_message_shows_while_its_decision_stands_and_all_that_are_kept_are_in_the_file()
    {
        await using var host = Host();
        var steps = new VerificationSteps(host, Database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        var first = await steps.AdminAsync();
        var second = await steps.AdminAsync();
        Assert.Equal(new Message(null, null, false), await MessageAsync(steps, claim));

        await DecidedAsync(steps, first, claim, "REJECT", "MISMATCH", Refusal);
        Assert.Equal(new Message(Refusal, null, true), await MessageAsync(steps, claim));

        // While the appeal waits, the page speaks of the appeal; the file still has what was written.
        await SentAsync(host, claim, "appeals", new { reason = "The shop has been ours since 2015, see the licence." });
        Assert.Equal(new Message(null, null, false), await MessageAsync(steps, claim));
        Assert.Equal([Refusal, null, null], InFile(await FileTextAsync(host, claim.ClaimantId)));

        await DecidedAsync(steps, second, claim, "UPHOLD", "NEW_EVIDENCE", Upheld);
        Assert.Equal(new Message(Upheld, null, true), await MessageAsync(steps, claim));
        Assert.Equal([Upheld, null, Upheld], InFile(await FileTextAsync(host, claim.ClaimantId)));

        await DecidedAsync(steps, second, claim, "REQUEST_INFO", "MORE_EVIDENCE_NEEDED", Question);
        Assert.Equal(new Message(null, Question, true), await MessageAsync(steps, claim));

        // Answered, the claim is in review again, as after the upheld appeal; the question isn't said to be a decision,
        // on the page or in the file.
        await SentAsync(host, claim, "respond", new { note = "Here it is." });
        Assert.Equal(new Message(null, null, false), await MessageAsync(steps, claim));
        Assert.Equal([null, Question, Upheld], InFile(await FileTextAsync(host, claim.ClaimantId)));

        await DecidedAsync(steps, second, claim, "APPROVE", "DOCUMENTS_VERIFIED", null);
        Assert.Equal(new Message(null, null, false), await MessageAsync(steps, claim));
        Assert.Equal([null, null, Upheld], InFile(await FileTextAsync(host, claim.ClaimantId)));
    }

    [Fact]
    public async Task A_message_with_a_denied_appeal_takes_the_refusals_place()
    {
        await using var host = Host();
        var steps = new VerificationSteps(host, Database);
        var claim = await steps.SubmittedClaimAsync(withPhoneMatch: true);
        await DecidedAsync(steps, await steps.AdminAsync(), claim, "REJECT", "MISMATCH", Refusal);
        await SentAsync(host, claim, "appeals", new { reason = "The shop has been ours since 2015, see the licence." });

        await DecidedAsync(steps, await steps.AdminAsync(), claim, "DENY", "DECISION_CONFIRMED", Denied);

        Assert.Equal(new Message(Denied, null, true), await MessageAsync(steps, claim));
        Assert.Equal([Denied, null, Denied], InFile(await FileTextAsync(host, claim.ClaimantId)));
    }

    private static async Task DecidedAsync(VerificationSteps steps, StaffMember staff, SubmittedClaim claim,
        string decision, string reasonCode, string? note)
    {
        var response = await steps.DecideAsync(staff.Token, claim,
            new { decision, reasonCode, note, internalNote = Internal });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task SentAsync(ProviderApiTestHost host, SubmittedClaim claim, string what, object body)
    {
        var response = await host.PostAsync($"/v1/provider/claims/{claim.ClaimId}/{what}", claim.ClaimantToken, body);
        Assert.True(response.IsSuccessStatusCode, $"{what}: {response.StatusCode}");
    }

    /// <summary>What the claim's page has for the claimant, and whether the list says that it is there.</summary>
    private sealed record Message(string? DecisionNote, string? InfoRequested, bool IsListed);

    private static async Task<Message> MessageAsync(VerificationSteps steps, SubmittedClaim claim)
    {
        var page = await steps.JsonAsync(claim.ClaimantToken, $"/v1/provider/claims/{claim.ClaimId}");
        var list = await steps.JsonAsync(claim.ClaimantToken, "/v1/provider/claims");
        return new Message(Text(page, "decisionNote"), Text(page, "infoRequested"),
            Only(list.GetProperty("items")).GetProperty("hasMessage").GetBoolean());
    }

    /// <summary>The message with the last decision, the last question, then the message with each appeal.</summary>
    private static List<string?> InFile(string text)
    {
        var claim = Only(JsonDocument.Parse(text).RootElement.GetProperty("claims"));
        return [Text(claim, "decisionNote"), Text(claim, "infoRequested"),
            .. claim.GetProperty("appeals").EnumerateArray().Select(appeal => Text(appeal, "decisionNote"))];
    }
}
