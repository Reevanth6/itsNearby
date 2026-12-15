using System.Net;
using Dapper;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-052 follow-up: who may hold a case (API-90.3, OPS-01, design §2, §8 and §15). Split from
/// <see cref="VerificationQueueTests"/> by responsibility.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class VerificationAssignTests(PostgresFixture database) : IAsyncLifetime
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
    public async Task A_rival_claimant_on_staff_cannot_take_or_be_given_the_case()
    {
        // OPS-01: the same "part of the case" check as the case read and the evidence viewer, so a rival claimant
        // never holds a case they then can't open (architect review of the ST-091 follow-up's merge).
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var first = await steps.SubmittedClaimAsync();
        var rival = await steps.SubmittedClaimAsync(asStaff: true);
        var moderator = await steps.StaffAsync();
        var path = $"/v1/admin/verification/{first.CaseId}/assign";

        var toRival = await host.PostAsync(path, moderator.Token, new { assigneeId = rival.ClaimantId });
        var byRival = await host.PostAsync(path, rival.ClaimantToken, new { });

        Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(toRival));
        Assert.Equal("conflict_of_interest", await AuthTestHost.ErrorCodeOf(byRival));
        Assert.Equal("SUBMITTED", await steps.ClaimStatusAsync(first.ClaimId));
    }

    [Fact]
    public async Task A_case_someone_else_holds_moves_only_when_reassigned()
    {
        // Design §8: taking a colleague's case is 409 unless the caller says reassign; the audit names both.
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var submitted = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        var colleague = await steps.StaffAsync();
        var path = $"/v1/admin/verification/{submitted.CaseId}/assign";
        await host.PostAsync(path, moderator.Token, new { });

        var taken = await host.PostAsync(path, colleague.Token, new { });
        var again = await host.PostAsync(path, moderator.Token, new { });
        var reassigned = await host.PostAsync(path, colleague.Token, new { reassign = true });

        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Equal("case_assigned_to_other", await AuthTestHost.ErrorCodeOf(taken));
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(HttpStatusCode.OK, reassigned.StatusCode);
        Assert.True((await ProviderApiTestHost.JsonAsync(reassigned)).GetProperty("assignee").GetProperty("isMe")
            .GetBoolean());
        Assert.Contains($"\"previousAssigneeId\": \"{moderator.UserId}\"",
            (await steps.AuditAsync("CASE_ASSIGNED", submitted.ClaimId)).Diff);
        // Two rows: the first take and the reassign. The holder's repeat take wrote nothing.
        Assert.Equal(2, await steps.AuditCountAsync("CASE_ASSIGNED", submitted.ClaimId));
    }

    [Fact]
    public async Task Two_staff_taking_a_case_at_the_same_moment_leave_one_assignee()
    {
        // CS-46, CS-48: both wait on the claim row a withdraw holds; whichever goes second sees the case taken.
        await using var host = new ProviderApiTestHost(database);
        var steps = new VerificationSteps(host, database);
        var submitted = await steps.SubmittedClaimAsync();
        var moderator = await steps.StaffAsync();
        var colleague = await steps.StaffAsync();
        var path = $"/v1/admin/verification/{submitted.CaseId}/assign";
        HttpResponseMessage[] responses;
        await using (var gate = await database.DataSource.OpenConnectionAsync())
        {
            await using var transaction = await gate.BeginTransactionAsync();
            await gate.ExecuteAsync("SELECT 1 FROM provider.claims WHERE id = @ClaimId FOR UPDATE",
                new { submitted.ClaimId }, transaction);
            var taking = new[]
            {
                host.PostAsync(path, moderator.Token, new { }), host.PostAsync(path, colleague.Token, new { })
            };
            Assert.True(await DatabaseLocks.WaitUntilWaitingAsync(database.DataSource, gate.ProcessID, 2));
            await transaction.CommitAsync();
            responses = await Task.WhenAll(taking);
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict],
            responses.Select(response => response.StatusCode).Order());
        Assert.Equal(1, await steps.AuditCountAsync("CASE_ASSIGNED", submitted.ClaimId));
    }
}
