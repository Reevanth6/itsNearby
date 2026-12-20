using System.Data.Common;
using Dapper;
using ItsNearby.Modules.Provider.Contracts;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// Provider's side of <see cref="IProviderOnboarding"/>: an open claim first (one indexed read), then the draft
/// creator's rule (<see cref="ProviderScope.CreatedOpenDraftAsync"/>). The claim's appeal window is the one its read
/// and its appeal use (<see cref="ClaimAppeals.IsAppealableSql"/>), on the database's clock.
/// </summary>
public sealed class ProviderOnboarding(ProviderScope scope, ClaimReviewOptions review) : IProviderOnboarding
{
    /// <summary>
    /// The submitted open claims (<see cref="ClaimStatuses.Open"/> without DRAFT): an appeal is under review again,
    /// so its claimant keeps provider mode (security S-13's tests found it missing, 2026-12-20).
    /// </summary>
    private static readonly string[] OpenStatuses =
        [ClaimStatuses.Submitted, ClaimStatuses.InReview, ClaimStatuses.InfoRequested, ClaimStatuses.Appealed];

    public async Task<bool> IsOnboardingAsync(DbConnection connection, DbTransaction? transaction, Guid userId,
        CancellationToken ct) =>
        await HoldsOpenClaimAsync(connection, transaction, userId, ct)
        || await scope.CreatedOpenDraftAsync((NpgsqlConnection)connection, (NpgsqlTransaction?)transaction, userId,
            ct);

    private Task<bool> HoldsOpenClaimAsync(DbConnection connection, DbTransaction? transaction, Guid userId,
        CancellationToken ct) =>
        connection.ExecuteScalarAsync<bool>(new CommandDefinition($"""
            SELECT EXISTS (
              SELECT 1 FROM provider.claims claim
              WHERE claim.claimant_user_id = @userId
                AND (claim.status = ANY(@open) OR {ClaimAppeals.IsAppealableSql}))
            """, new { userId, open = OpenStatuses, appealWindowDays = review.AppealWindowDays }, transaction,
            cancellationToken: ct));
}
