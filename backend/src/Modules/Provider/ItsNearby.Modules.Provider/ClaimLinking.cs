using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Media.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// API-90.4b (AD-03 Link to existing listing, DEC-045, design §27.2, §29, §30): a claim on the claimant's own draft
/// moves to the published listing the draft duplicates. One transaction, the claimant lock, then both business locks
/// in id order, then rows (§8). The listing doesn't change: a link gives no edit right (INV-04).
/// </summary>
public sealed class ClaimLinking(IDbConnectionFactory database, ISearchVocabularySource vocabularySource,
    DecisionDependencies dependencies)
{
    public async Task<Result<CaseDto>> LinkAsync(StaffCaller caller, Guid caseId, int claimVersion,
        LinkClaimRequest request, CancellationToken ct)
    {
        if (CaseActions.ProblemOf(request) is { } invalid) return Result<CaseDto>.Fail(invalid);
        var target = request.BusinessId!.Value;
        var vocabulary = await vocabularySource.GetAsync(ct);
        await using (var connection = await database.OpenAsync(ct))
        {
            await using var transaction = await connection.BeginTransactionAsync(ct);
            var scope = new CaseActionScope(connection, transaction, caller.UserId, dependencies);
            var sides = await connection.QuerySingleOrDefaultAsync<(Guid ClaimantId, Guid BusinessId)?>(
                new CommandDefinition("""
                    SELECT claim.claimant_user_id, claim.business_id FROM provider.verification_cases review
                    JOIN provider.claims claim ON claim.id = review.claim_id WHERE review.id = @caseId
                    """, new { caseId }, transaction, cancellationToken: ct));
            if (sides is not { } found) return Result<CaseDto>.Fail(VerificationErrors.CaseNotFound);
            await ProviderLocks.LockClaimantAsync(connection, transaction, found.ClaimantId, ct);
            foreach (var business in new[] { found.BusinessId, target }.Distinct().Order())
                await ProviderLocks.LockBusinessAsync(connection, transaction, business, ct);

            var locked = await CaseActions.LockRowsAsync(scope, caseId, ct);
            if (await ProblemOfAsync(scope, locked, (target, claimVersion), vocabulary, ct) is { } refused)
                return Result<CaseDto>.Fail(refused);
            await new LinkWrites(scope, locked, target).ApplyAsync(request.Note!, ct);
            await transaction.CommitAsync(ct);
        }
        return await dependencies.Cases.GetAsync(caller.UserId, caseId, ct);
    }

    /// <summary>What, who, then which target, in the order a caller can fix them (design §27.2, §29, S-11).</summary>
    private static async Task<Error?> ProblemOfAsync(CaseActionScope scope, ActionCase locked,
        (Guid Target, int ClaimVersion) asked, SearchVocabulary vocabulary, CancellationToken ct)
    {
        var draft = await scope.Connection.QuerySingleAsync<LinkedDraft>(new CommandDefinition("""
            SELECT display_name AS name, publication_status AS publicationStatus, created_by AS createdBy
            FROM provider.businesses WHERE id = @BusinessId
            """, new { locked.BusinessId }, scope.Transaction, cancellationToken: ct));
        var isClaimantsDraft = draft.PublicationStatus == "DRAFT" && draft.CreatedBy == locked.ClaimantId;
        if (!CaseActions.IsLinkable(locked.ClaimType, isClaimantsDraft, locked.CaseStatus, locked.Queue))
            return CaseActionErrors.CaseNotLinkable;
        if (await CaseActions.CallerProblemAsync(scope, locked, asked.ClaimVersion, ct) is { } callerProblem)
            return callerProblem;
        if (await scope.Dependencies.Staff.HoldsBusinessRoleAsync(scope.Connection, scope.Transaction, scope.Caller,
                asked.Target, ct))
            return VerificationErrors.ConflictOfInterest;
        return await TargetProblemAsync(scope, locked, (asked.Target, draft.Name), vocabulary, ct);
    }

    /// <summary>
    /// Q8: only a duplicate match of the draft, run again under the locks, so no one can move a claim to an
    /// arbitrary listing. Then the listing must be claimable by this claimant, as at claim creation (API-40.18).
    /// </summary>
    private static async Task<Error?> TargetProblemAsync(CaseActionScope scope, ActionCase locked,
        (Guid Id, string DraftName) target, SearchVocabulary vocabulary, CancellationToken ct)
    {
        var candidates = await LinkCandidates.FindAsync(scope.Connection, scope.Transaction,
            (locked.BusinessId, target.DraftName), vocabulary, ct);
        var candidate = candidates.FirstOrDefault(match => match.BusinessId == target.Id);
        if (candidate is null) return CaseActionErrors.NotALinkCandidate;
        if (!candidate.Claimable) return ProviderErrors.TransferRequired;
        var hasOpenClaim = await scope.Connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (SELECT 1 FROM provider.claims
                           WHERE business_id = @Id AND claimant_user_id = @ClaimantId AND status = ANY(@open))
            """, new { target.Id, locked.ClaimantId, open = ClaimStatuses.Open.ToArray() }, scope.Transaction,
            cancellationToken: ct));
        return hasOpenClaim ? CaseActionErrors.LinkTargetNotClaimable : null;
    }

    private sealed record LinkedDraft(string Name, string PublicationStatus, Guid? CreatedBy);
}

/// <summary>
/// The listings a draft may be linked to (design §29, Q8): the duplicate match of the draft's name, public phones and
/// public addresses (ST-119 design §2.4), published listings only, never the draft itself or another draft.
/// </summary>
public static class LinkCandidates
{
    public static async Task<IReadOnlyList<DuplicateCandidate>> FindAsync(Npgsql.NpgsqlConnection connection,
        Npgsql.NpgsqlTransaction transaction, (Guid DraftId, string DraftName) draft, SearchVocabulary vocabulary,
        CancellationToken ct)
    {
        // An empty caller matches no one's draft, so only published listings come back.
        var matches = await DuplicateFinder.FindInAsync(connection, transaction,
            new DuplicateQuery(Guid.Empty, draft.DraftName, null, null, null) { DraftId = draft.DraftId }, vocabulary,
            ct);
        return matches.Where(match => match.BusinessId != draft.DraftId).ToList();
    }
}

/// <summary>The writes of one link, in the transaction that holds its locks (CS-47).</summary>
internal sealed class LinkWrites(CaseActionScope scope, ActionCase locked, Guid target)
{
    public async Task ApplyAsync(string note, CancellationToken ct)
    {
        var now = scope.Dependencies.Clock.UtcNow.UtcDateTime;
        var claimType = await ClaimTypeOfAsync(ct);
        await MoveClaimAsync(claimType, now, ct);
        await KeepWordsAsync(ct);
        // S-2, S-12: routing sees a phone OTP only while it still counts (PhoneOtpProof).
        var attachedTypes = (await scope.Connection.QueryAsync<string>(new CommandDefinition(
            "SELECT evidence_type FROM provider.claim_evidence WHERE claim_id = @ClaimId",
            new { locked.ClaimId }, scope.Transaction, cancellationToken: ct)))
            .Where(type => PhoneOtpProof.Keeps(type, isLinked: true)).ToList();
        var (conflictGroupId, routedQueue) = await ClaimRouting.RouteAsync(
            new RoutedClaim(scope.Connection, scope.Transaction, locked.ClaimantId, locked.ClaimId, target),
            attachedTypes, scope.Dependencies.Ids, ct);
        // §29: a link never lowers the review a case gets; an escalated or S-2 case stays with the admins. S-2 alone
        // routes a listing the claimant created themselves STANDARD, so this guard is what keeps that case HIGH_RISK.
        var queue = routedQueue == CaseQueues.Standard && locked.Queue == CaseQueues.HighRisk
            ? CaseQueues.HighRisk
            : routedQueue;
        await MoveCaseAsync(queue, conflictGroupId, now, ct);
        await ArchiveDraftAsync(now, ct);
        var noteId = await CaseActions.WriteNoteAsync(scope, locked.CaseId, note, now, ct);
        await CaseActions.AuditAsync(scope, (AuditActions.ClaimLinked, locked.ClaimId, target),
            (CaseActions.LinkedToExisting,
                // The audit's diff keys are a reviewed list: from and to are the businesses here.
                new { caseId = locked.CaseId, from = locked.BusinessId, to = target, queue, noteId }), ct);
        await scope.Dependencies.Outbox.WriteAsync(scope.Connection, scope.Transaction, ProviderEvents.ClaimLinked,
            "Claim", locked.ClaimId,
            new ClaimLinkedPayload(locked.ClaimId, locked.BusinessId, target, locked.ClaimantId),
            scope.Dependencies.Actors.CurrentCorrelationId(), scope.Caller);
    }

    /// <summary>The claim type the listing takes, as at claim creation (API-40.18).</summary>
    private async Task<string> ClaimTypeOfAsync(CancellationToken ct)
    {
        var management = await scope.Connection.QuerySingleAsync<string>(new CommandDefinition(
            "SELECT management_status FROM provider.businesses WHERE id = @target", new { target },
            scope.Transaction, cancellationToken: ct));
        return management == BusinessStatuses.Unmanaged ? ClaimTypes.ReclaimUnmanaged : ClaimTypes.ClaimExisting;
    }

    /// <summary>
    /// The claim names the listing; its history says why. A storefront photo was measured against the draft, so
    /// its band no longer describes this claim (architect review §28).
    /// </summary>
    private Task MoveClaimAsync(string claimType, DateTime now, CancellationToken ct) =>
        scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.claims
            SET business_id = @target, claim_type = @claimType, updated_at = @now, version = version + 1
            WHERE id = @ClaimId;
            INSERT INTO provider.claim_status_history (id, claim_id, from_status, to_status, actor_user_id, reason_code)
            VALUES (@historyId, @ClaimId, @ClaimStatus, @ClaimStatus, @caller, @reason);
            UPDATE provider.claim_evidence SET geotag_band = @notMeasured
            WHERE claim_id = @ClaimId AND evidence_type = 'STOREFRONT_PHOTO';
            """, new
        {
            target, claimType, now, locked.ClaimId, locked.ClaimStatus, caller = scope.Caller,
            historyId = scope.Dependencies.Ids.NewId(), reason = CaseActions.LinkedToExisting,
            notMeasured = GeotagBandCodes.NotMeasured
        }, scope.Transaction, cancellationToken: ct));

    /// <summary>
    /// PROV-02.1 (ST-119 design §4.5): what the claimant wrote in their own draft becomes their private draft of the
    /// listing, or they would write it again. A claim on an own draft can't hold one before this. The listing itself
    /// doesn't change (INV-04).
    /// </summary>
    private Task KeepWordsAsync(CancellationToken ct) =>
        scope.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.claim_listing_drafts (claim_id, display_name, description, website_url)
            SELECT @ClaimId, display_name, description, website_url FROM provider.businesses WHERE id = @BusinessId
            """, new { locked.ClaimId, locked.BusinessId }, scope.Transaction, cancellationToken: ct));

    /// <summary>Back in a queue, open and unassigned; the due date is kept; S-11 remembers who linked it.</summary>
    private Task MoveCaseAsync(string queue, Guid? conflictGroupId, DateTime now, CancellationToken ct) =>
        scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.claims SET conflict_group_id = @conflictGroupId WHERE id = @ClaimId;
            UPDATE provider.verification_cases
            SET queue = @queue, status = 'OPEN', assigned_to = NULL, assigned_at = NULL,
                linked_at = @now, linked_by = @caller, updated_at = @now, version = version + 1
            WHERE id = @CaseId
            """, new { queue, conflictGroupId, now, caller = scope.Caller, locked.ClaimId, locked.CaseId },
            scope.Transaction, cancellationToken: ct));

    /// <summary>The draft was never public; it is kept, ARCHIVED, as a deleted claimant's drafts are (§29).</summary>
    private Task ArchiveDraftAsync(DateTime now, CancellationToken ct) =>
        scope.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.businesses SET publication_status = 'ARCHIVED', archived_at = @now
            WHERE id = @BusinessId;
            INSERT INTO provider.business_status_history
              (id, business_id, dimension, from_status, to_status, reason_code, evidence_ref, actor_user_id,
               occurred_at)
            VALUES (@historyId, @BusinessId, 'PUBLICATION', 'DRAFT', 'ARCHIVED', @reason, @ClaimId, @caller, @now)
            """, new
        {
            now, locked.BusinessId, locked.ClaimId, caller = scope.Caller, historyId = scope.Dependencies.Ids.NewId(),
            reason = CaseActions.LinkedToExisting
        }, scope.Transaction, cancellationToken: ct));
}
