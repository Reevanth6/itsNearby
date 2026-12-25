using Dapper;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>A claim being routed, under its business's advisory lock, by the claimant it belongs to.</summary>
internal sealed record RoutedClaim(NpgsqlConnection Connection, NpgsqlTransaction Transaction, Guid ClaimantId,
    Guid ClaimId, Guid BusinessId);

/// <summary>
/// Which queue a claim's case goes to (PROV-03.3, security ST-052 S-2): at submit, and again when a moderator links
/// the claim to an existing listing (API-90.4b, design §29). One rule for both, so the two can't drift.
/// </summary>
internal static class ClaimRouting
{
    /// <summary>Claims under review that a new claim on the same business conflicts with (PROV-03.3).</summary>
    public static readonly string[] PendingStatuses =
        [ClaimStatuses.Submitted, ClaimStatuses.InReview, ClaimStatuses.InfoRequested, ClaimStatuses.Appealed];

    /// <summary>
    /// CONFLICT when another claim on the business is pending (the group is formed here), else HIGH_RISK by S-2,
    /// else STANDARD. The caller holds the business lock, so the pending claims can't change meanwhile.
    /// </summary>
    public static async Task<(Guid? ConflictGroupId, string Queue)> RouteAsync(RoutedClaim claim,
        IReadOnlyList<string> attachedTypes, IIdGenerator ids, CancellationToken ct)
    {
        var conflictGroupId = await GroupConflictsAsync(claim, ids, ct);
        if (conflictGroupId is not null) return (conflictGroupId, CaseQueues.Conflict);
        return (null, await IsHighRiskAsync(claim, attachedTypes, ct) ? CaseQueues.HighRisk : CaseQueues.Standard);
    }

    /// <summary>The conflict group this claim joins, or null when no other claim on the business is pending.</summary>
    private static async Task<Guid?> GroupConflictsAsync(RoutedClaim claim, IIdGenerator ids, CancellationToken ct)
    {
        var pending = (await claim.Connection.QueryAsync<PendingClaim>(new CommandDefinition("""
            SELECT id, conflict_group_id AS conflictGroupId FROM provider.claims
            WHERE business_id = @businessId AND id <> @claimId AND status = ANY(@pendingStatuses)
            ORDER BY id
            FOR UPDATE
            """, new { claim.BusinessId, claim.ClaimId, pendingStatuses = PendingStatuses }, claim.Transaction,
            cancellationToken: ct))).ToList();
        if (pending.Count == 0) return null;

        var groupId = pending.Select(other => other.ConflictGroupId).FirstOrDefault(id => id is not null)
                      ?? ids.NewId();
        await claim.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.claims
            SET conflict_group_id = @groupId, updated_at = now(), version = version + 1
            WHERE id = ANY(@claimIds);
            UPDATE provider.verification_cases
            SET queue = 'CONFLICT', updated_at = now(), version = version + 1
            WHERE claim_id = ANY(@claimIds) AND status NOT IN ('DECIDED','CLOSED') AND queue <> 'CONFLICT';
            """, new { groupId, claimIds = pending.Select(other => other.Id).ToArray() }, claim.Transaction,
            cancellationToken: ct));
        return groupId;
    }

    /// <summary>
    /// Security review ST-052 S-2: a claim on someone else's published listing with no phone proof, or on a draft
    /// made despite a duplicate warning, is decided by a platform admin (HIGH_RISK). So is every claim on a business
    /// that lost its owner, whatever proves it (BUG-032, S-9); a listing nobody ever owned follows the first rule.
    /// </summary>
    private static async Task<bool> IsHighRiskAsync(RoutedClaim claim, IReadOnlyList<string> attachedTypes,
        CancellationToken ct)
    {
        var business = await claim.Connection.QuerySingleAsync<RoutedBusiness>(new CommandDefinition("""
            SELECT publication_status AS publicationStatus, created_by AS createdBy,
                   duplicate_acknowledged_at AS duplicateAcknowledgedAt,
                   management_status = @unmanaged AND management_changed_at IS NOT NULL AS lostItsOwner
            FROM provider.businesses WHERE id = @BusinessId
            """, new { claim.BusinessId, unmanaged = ManagementStatuses.Unmanaged }, claim.Transaction,
            cancellationToken: ct));
        var isSomeoneElsesListing = business.PublicationStatus == "PUBLISHED" && business.CreatedBy != claim.ClaimantId
                                    && !attachedTypes.Contains(PhoneOtpProof.EvidenceType);
        return isSomeoneElsesListing || business.DuplicateAcknowledgedAt is not null
               || business.LostItsOwner;
    }

    private sealed record PendingClaim(Guid Id, Guid? ConflictGroupId);

    private sealed record RoutedBusiness(string PublicationStatus, Guid? CreatedBy, DateTime? DuplicateAcknowledgedAt,
        bool LostItsOwner);
}
