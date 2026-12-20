using System.Text.Json;
using Dapper;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-054 design §9.1 and §9.2 items 5 and 6: MeDto's <c>hasProviderOnboarding</c> (ARC-07.7.1, DEC-059 item 3) for a
/// draft's creator and an open claim's claimant, in <c>/me</c> and in the sign-in answer; and the claim read's
/// <c>respondBy</c>, <c>appealUntil</c> and <c>decisionFinal</c> from the server's settings (UX review M4).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ProviderOnboardingTests(PostgresFixture database) : IAsyncLifetime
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
    public async Task A_user_with_no_draft_and_no_claim_is_not_onboarding()
    {
        await using var host = new ProviderApiTestHost(database);
        var user = await host.SignInAsync();

        var me = await MeAsync(host, user);

        Assert.Equal((false, false), (me.GetProperty("hasProviderAccess").GetBoolean(),
            me.GetProperty("hasProviderOnboarding").GetBoolean()));
    }

    [Fact]
    public async Task A_drafts_creator_is_onboarding_in_me_the_next_sign_in_and_a_refresh()
    {
        await using var host = new ProviderApiTestHost(database);
        var phone = AuthTestHost.NewPhone();
        var first = await host.Auth.SignInWithConsentsAsync(phone);
        var token = AuthTestHost.AccessTokenOf(first);

        await host.CreateDraftAsync(token);
        var again = await host.Auth.SignInAsync(phone);
        var refreshed = await AuthTestHost.ReadJsonAsync(
            await host.Auth.RefreshAsync(AuthTestHost.RefreshTokenOf(again)));

        Assert.False(first.GetProperty("user").GetProperty("hasProviderOnboarding").GetBoolean());
        Assert.True((await MeAsync(host, token)).GetProperty("hasProviderOnboarding").GetBoolean());
        Assert.True(again.GetProperty("user").GetProperty("hasProviderOnboarding").GetBoolean());
        Assert.True(refreshed.GetProperty("user").GetProperty("hasProviderOnboarding").GetBoolean());
    }

    [Fact]
    public async Task A_draft_that_was_published_or_is_archived_no_longer_counts()
    {
        await using var host = new ProviderApiTestHost(database);
        var creator = await host.SignInAsync();
        var businessId = Guid.Parse(await host.CreateDraftAsync(creator));

        await ExecuteAsync("UPDATE provider.businesses SET publication_status = 'PUBLISHED' WHERE id = @id",
            businessId);
        var published = await MeAsync(host, creator);
        await ExecuteAsync("""
            UPDATE provider.businesses SET publication_status = 'DRAFT', archived_at = now() WHERE id = @id
            """, businessId);
        var archived = await MeAsync(host, creator);

        Assert.False(published.GetProperty("hasProviderOnboarding").GetBoolean());
        Assert.False(archived.GetProperty("hasProviderOnboarding").GetBoolean());
    }

    [Theory]
    [InlineData("SUBMITTED", 0, true)]
    [InlineData("INFO_REQUESTED", 0, true)]
    [InlineData("REJECTED", 29, true)]
    [InlineData("REJECTED", 31, false)]
    [InlineData("WITHDRAWN", 0, false)]
    [InlineData("APPROVED", 0, false)]
    public async Task A_claimant_is_onboarding_while_the_claim_is_open_or_appealable(string status, int daysAgo,
        bool isOnboarding)
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var (claimId, _) = await ClaimSteps.SubmittedClaimAsync(host, database, claimant);
        if (status != "SUBMITTED")
            await ClaimSteps.DecideAsync(database, claimId, status, "A note.", TimeSpan.FromDays(daysAgo));

        var me = await MeAsync(host, claimant);

        Assert.Equal(isOnboarding, me.GetProperty("hasProviderOnboarding").GetBoolean());
    }

    [Fact]
    public async Task An_information_request_says_when_it_expires_unanswered()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var (claimId, _) = await ClaimSteps.SubmittedClaimAsync(host, database, claimant);
        await ClaimSteps.DecideAsync(database, claimId, "INFO_REQUESTED", "A clearer licence, please.",
            TimeSpan.FromDays(2));

        var claim = await ClaimAsync(host, claimant, claimId);

        var askedAt = await ScalarAsync<DateTime>("""
            SELECT max(occurred_at) FROM provider.claim_status_history
            WHERE claim_id = @id AND to_status = 'INFO_REQUESTED'
            """, Guid.Parse(claimId));
        Assert.Equal(new DateTimeOffset(askedAt, TimeSpan.Zero).AddDays(14),
            claim.GetProperty("respondBy").GetDateTimeOffset());
        Assert.Equal(JsonValueKind.Null, claim.GetProperty("appealUntil").ValueKind);
        Assert.False(claim.GetProperty("decisionFinal").GetBoolean());
    }

    [Fact]
    public async Task A_rejection_says_until_when_it_may_be_appealed_and_then_that_it_is_final()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var (claimId, _) = await ClaimSteps.SubmittedClaimAsync(host, database, claimant);
        await ClaimSteps.DecideAsync(database, claimId, "REJECTED", "Another shop.", TimeSpan.FromDays(3));
        var decidedAt = await ScalarAsync<DateTime>("SELECT decided_at FROM provider.claims WHERE id = @id",
            Guid.Parse(claimId));

        var appealable = await ClaimAsync(host, claimant, claimId);
        await ExecuteAsync("UPDATE provider.claims SET decided_at = now() - interval '31 days' WHERE id = @id",
            Guid.Parse(claimId));
        var past = await ClaimAsync(host, claimant, claimId);

        // ClaimReviewOptions.AppealWindowDays, 30 by default.
        Assert.Equal(new DateTimeOffset(decidedAt, TimeSpan.Zero).AddDays(30),
            appealable.GetProperty("appealUntil").GetDateTimeOffset());
        Assert.False(appealable.GetProperty("decisionFinal").GetBoolean());
        Assert.Equal(JsonValueKind.Null, appealable.GetProperty("respondBy").ValueKind);
        Assert.Equal(JsonValueKind.Null, past.GetProperty("appealUntil").ValueKind);
        Assert.True(past.GetProperty("decisionFinal").GetBoolean());
    }

    [Fact]
    public async Task A_claim_in_review_has_no_dates_and_is_not_final()
    {
        await using var host = new ProviderApiTestHost(database);
        var claimant = await host.SignInAsync();
        var (claimId, _) = await ClaimSteps.SubmittedClaimAsync(host, database, claimant);

        var claim = await ClaimAsync(host, claimant, claimId);

        Assert.Equal(JsonValueKind.Null, claim.GetProperty("respondBy").ValueKind);
        Assert.Equal(JsonValueKind.Null, claim.GetProperty("appealUntil").ValueKind);
        Assert.False(claim.GetProperty("decisionFinal").GetBoolean());
    }

    private static async Task<JsonElement> MeAsync(ProviderApiTestHost host, string token) =>
        await ProviderApiTestHost.JsonAsync(await host.SendAsync(HttpMethod.Get, "/v1/me", token));

    private static async Task<JsonElement> ClaimAsync(ProviderApiTestHost host, string claimant, string claimId) =>
        await ProviderApiTestHost.JsonAsync(
            await host.SendAsync(HttpMethod.Get, $"/v1/provider/claims/{claimId}", claimant));

    private async Task ExecuteAsync(string sql, Guid id)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, new { id });
    }

    private async Task<T> ScalarAsync<T>(string sql, Guid id)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return (await connection.ExecuteScalarAsync<T>(sql, new { id }))!;
    }
}
