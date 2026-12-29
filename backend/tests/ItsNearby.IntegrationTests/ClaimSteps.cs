using System.Net;
using Dapper;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// A claimant's steps the claim tests share (ST-050): a submitted claim with its two pieces of evidence, and a
/// moderator's decision set directly (the moderator's side is ST-052).
/// </summary>
internal static class ClaimSteps
{
    /// <summary>Stands in for the moderator (ST-052): the decision, its note and time, and the case's state.</summary>
    public static async Task DecideAsync(PostgresFixture database, string claimId, string status, string note,
        TimeSpan? decidedAgo = null, string caseStatus = "OPEN")
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            UPDATE provider.claims
            SET status = @status, decision_note = @note, decided_at = now() - @ago, updated_at = now() - @ago
            WHERE id = @id;
            UPDATE provider.claims SET closed_at = closed_at - @ago WHERE id = @id;
            UPDATE provider.verification_cases SET status = @caseStatus WHERE claim_id = @id;
            INSERT INTO provider.claim_status_history (id, claim_id, from_status, to_status, occurred_at)
            VALUES (@historyId, @id, 'IN_REVIEW', @status, now() - @ago);
            """, new
        {
            id = Guid.Parse(claimId), status, note, ago = decidedAgo ?? TimeSpan.Zero, caseStatus,
            historyId = Guid.CreateVersion7()
        });
    }

    /// <summary>
    /// How long ago a window of this many days began, when its last day is today in India: a minute after that first
    /// day began, or, with <paramref name="isOver"/>, a minute before it, so the last day was yesterday (BUG-046).
    /// </summary>
    public static TimeSpan WindowBegan(int days, bool isOver)
    {
        var timeInIndia = DateTime.UtcNow.AddHours(5.5).TimeOfDay;
        // Just before midnight the database may already be in the next day: an open window's last day is tomorrow then.
        if (!isOver && timeInIndia > TimeSpan.FromHours(23.9)) timeInIndia -= TimeSpan.FromDays(1);
        return TimeSpan.FromDays(days) + timeInIndia + TimeSpan.FromMinutes(isOver ? 1 : -1);
    }

    /// <summary>A submitted claim on "Closed Plumbing", and the id of its licence evidence.</summary>
    public static async Task<(string ClaimId, string EvidenceId)> SubmittedClaimAsync(ProviderApiTestHost host,
        PostgresFixture database, string claimant)
    {
        var created = await host.ClaimAsync(claimant, ClosedBusiness, "RECLAIM_UNMANAGED");
        var claimId = (await ProviderApiTestHost.JsonAsync(created)).GetProperty("id").GetString()!;
        var evidenceId = await AttachAsync(host, database, claimant, claimId, "TRADE_LICENSE", "application/pdf");
        await AttachAsync(host, database, claimant, claimId, "STOREFRONT_PHOTO", "image/png");
        Assert.Equal(HttpStatusCode.OK,
            (await host.PostAsync($"/v1/provider/claims/{claimId}/submit", claimant)).StatusCode);
        return (claimId, evidenceId);
    }

    private static async Task<string> AttachAsync(ProviderApiTestHost host, PostgresFixture database,
        string claimant, string claimId, string evidenceType, string mimeType)
    {
        var mediaId = await EvidenceFiles.UploadAsync(host, database, claimant, mimeType);
        var response = await host.SendAsync(HttpMethod.Post, $"/v1/provider/claims/{claimId}/evidence", claimant,
            new { evidenceType, mediaAssetId = mediaId, reference = (string?)null });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ProviderApiTestHost.JsonAsync(response)).GetProperty("id").GetString()!;
    }
}
