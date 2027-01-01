using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Media.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>API-90.2: one case as staff see it (AD-03; ST-052 design §4; security ST-050 S-6).</summary>
public sealed record CaseDto(CaseInfoDto Case, CaseClaimDto Claim, CaseClaimantDto Claimant,
    CaseBusinessDto Business, IReadOnlyList<CaseEvidenceDto> Evidence, IReadOnlyList<CaseConflictDto> Conflicts,
    CaseHistoryDto History, IReadOnlyList<string> RiskSignals, IReadOnlyList<LinkCandidateDto> LinkCandidates);

/// <summary>
/// <c>Escalation</c> and <c>LinkedAt</c> are AD-03's two moves (DEC-045); staff only, never the claimant (S-5).
/// <c>DecisionBar</c>: why the caller can't take or decide it (<see cref="DecisionBars"/>), null when they can.
/// </summary>
public sealed record CaseInfoDto(Guid Id, string Queue, string Status, DateTimeOffset SlaDueAt, string SlaState,
    CaseAssigneeDto? Assignee, CaseEscalationDto? Escalation, DateTimeOffset? LinkedAt, string? DecisionBar);

public sealed record CaseEscalationDto(string ReasonCode, DateTimeOffset At);

/// <summary>A listing the claim may be linked to (API-90.4b, Q8): a duplicate match of the draft's name.</summary>
public sealed record LinkCandidateDto(Guid BusinessId, string Name, string? LocalityName, string MatchScore,
    bool Claimable);

/// <summary>
/// <c>WordsDeletedAt</c>: when the claim's words went (DEC-099); its notes, and those of the history, are null then.
/// </summary>
public sealed record CaseClaimDto(Guid Id, string ClaimType, string Relationship, string Status, string? Note,
    DateTimeOffset? SubmittedAt, DateTimeOffset? DecidedAt, string? DecisionReasonCode, string? DecisionNote,
    DateTimeOffset? WordsDeletedAt, int Version);

/// <summary>The claimant, masked (UX-AD-05), with every other claim of theirs (S-6).</summary>
public sealed record CaseClaimantDto(Guid Id, string MaskedPhone, string AccountStatus,
    DateTimeOffset AccountCreatedAt, IReadOnlyList<OtherClaimDto> OtherClaims);

public sealed record OtherClaimDto(Guid ClaimId, string BusinessName, string Status, DateTimeOffset CreatedAt);

public sealed record CaseBusinessDto(Guid Id, string Name, string VerificationStatus, string PublicationStatus,
    string ManagementStatus, bool IsClaimantsDraft, DateTimeOffset? DuplicateAcknowledgedAt);

/// <summary>
/// No file and no reference: the viewer opens those, audited (design §5). <c>HasFile</c> is false once it was purged.
/// <c>GeotagBand</c> is a storefront photo's distance band as the photo records it (ST-052 slice 4, S-8: editable by
/// its uploader, a signal only).
/// <c>PurgeReason</c> says why staff deleted it (<see cref="EvidencePurgeReasons"/>); null when its time was over.
/// </summary>
public sealed record CaseEvidenceDto(Guid Id, string EvidenceType, string Status, bool HasFile, bool HasReference,
    bool IsPurged, DateTimeOffset UploadedAt, string? GeotagBand, string? PurgeReason);

public sealed record CaseConflictDto(Guid ClaimId, string MaskedPhone, string Status, DateTimeOffset? SubmittedAt);

public sealed record CaseHistoryDto(IReadOnlyList<CaseMoveDto> Moves, IReadOnlyList<CaseResponseDto> Responses,
    IReadOnlyList<CaseAppealDto> Appeals, IReadOnlyList<StaffNoteDto> StaffNotes);

/// <summary>A decision's, an escalation's or a link's internal note: staff read it, the claimant never (S-5).</summary>
public sealed record StaffNoteDto(string? Note, Guid AuthorId, DateTimeOffset At);

public sealed record CaseMoveDto(string? From, string To, string? ReasonCode, bool IsByStaff, DateTimeOffset At);

public sealed record CaseResponseDto(string? Note, int EvidenceCount, DateTimeOffset At);

/// <summary>
/// An appeal and the files it sent with its reason (ST-093, AD-08 "new evidence"), ids of the case's evidence; empty
/// for an appeal with none. Several appeals per claim are possible (upheld, rejected again, appealed again).
/// </summary>
public sealed record CaseAppealDto(string? Reason, string Status, DateTimeOffset At, IReadOnlyList<Guid> EvidenceIds);

/// <summary>Risk signals (design §4): codes for staff, computed at read, never shown to the claimant (S-5).</summary>
public static class RiskSignals
{
    public const string DraftCreatedJustBeforeSubmit = "DRAFT_CREATED_JUST_BEFORE_SUBMIT";
    public const string NewAccount = "NEW_ACCOUNT";
    public const string NoPhoneMatch = "NO_PHONE_MATCH";
    public const string DuplicateDismissed = "DUPLICATE_DISMISSED";
    public const string EarlierRejection = "EARLIER_REJECTION";
    public const string GeotagFar = "GEOTAG_FAR";

    /// <summary>
    /// ST-120 (security review S-1): customers can visit the business, and no photo of its front was ever sent: the
    /// claimant sent a work photo, and a shop came after it, or by a link to a listing.
    /// </summary>
    public const string ShopWithoutPhoto = "SHOP_WITHOUT_PHOTO";

    public static readonly TimeSpan DraftWindow = TimeSpan.FromHours(24);
    public static readonly TimeSpan NewAccountWindow = TimeSpan.FromDays(7);
}

/// <summary>
/// Reads a case for staff. Staff who are part of it (the claimant, another claimant in its conflict group, or
/// anyone holding a role on the business) get 403: they must not see the other side's evidence (design §2).
/// </summary>
public sealed class VerificationCaseReader(IDbConnectionFactory database, IStaffQueries staff, IClock clock,
    ISearchVocabularySource vocabularySource)
{
    public async Task<Result<CaseDto>> GetAsync(Guid caller, Guid caseId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var core = await CaseCoreReads.FindAsync(connection, caseId, ct);
        if (core is null) return Result<CaseDto>.Fail(VerificationErrors.CaseNotFound);
        if (await CaseParticipants.IsPartOfCaseAsync(connection, null, staff,
                (caller, new CaseSides(core.ClaimantId, core.ConflictGroupId, core.BusinessId)), ct))
            return Result<CaseDto>.Fail(VerificationErrors.ConflictOfInterest);
        var conflicts = await CaseCoreReads.ConflictsAsync(connection, core, ct);

        var people = await staff.SummariesAsync(connection, null,
            [core.ClaimantId, .. conflicts.Select(conflict => conflict.ClaimantId)], ct);
        // Every claimant has a users row: deletion anonymises it, never deletes it (DB-01.4).
        var claimant = people.Single(person => person.Id == core.ClaimantId);
        var evidence = await CaseCoreReads.EvidenceAsync(connection, core.ClaimId, ct);
        var otherClaims = await CaseCoreReads.OtherClaimsAsync(connection, core, ct);
        var history = await CaseCoreReads.HistoryAsync(connection, core, ct);
        return Result<CaseDto>.Ok(new CaseDto(core.CaseInfo(caller, clock.UtcNow), core.Claim(),
            new CaseClaimantDto(core.ClaimantId, claimant.MaskedPhone, claimant.Status, claimant.CreatedAt,
                otherClaims),
            core.Business(), evidence,
            conflicts.Select(conflict => conflict.ToDto(people)).ToList(), history,
            SignalsOf(core, claimant, evidence, otherClaims), await LinkCandidatesAsync(connection, core, ct)));
    }

    /// <summary>
    /// Only an open case on the claimant's own new business can be linked (design §29), so only it pays for the
    /// match. The link checks its target again, under its locks: this list is for the form.
    /// </summary>
    private async Task<IReadOnlyList<LinkCandidateDto>> LinkCandidatesAsync(NpgsqlConnection connection,
        CaseCore core, CancellationToken ct)
    {
        if (!CaseActions.IsLinkable(core.ClaimType, core.IsClaimantsDraft, core.CaseStatus, core.Queue)) return [];
        var vocabulary = await vocabularySource.GetAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var matches = await LinkCandidates.FindAsync(connection, transaction, (core.BusinessId, core.BusinessName),
            vocabulary, ct);
        await transaction.CommitAsync(ct);
        return matches.Select(match => new LinkCandidateDto(match.BusinessId, match.Name, match.LocalityName,
            match.MatchScore, match.Claimable)).ToList();
    }

    private static List<string> SignalsOf(CaseCore core, StaffUserSummary claimant,
        IReadOnlyList<CaseEvidenceDto> evidence, IReadOnlyList<OtherClaimDto> otherClaims)
    {
        var submittedAt = core.SubmittedAtUtc;
        var signals = new List<string>();
        if (core.IsClaimantsDraft && submittedAt - core.BusinessCreatedAtUtc < RiskSignals.DraftWindow)
            signals.Add(RiskSignals.DraftCreatedJustBeforeSubmit);
        if (submittedAt - claimant.CreatedAt < RiskSignals.NewAccountWindow)
            signals.Add(RiskSignals.NewAccount);
        if (!evidence.Any(item => PhoneOtpProof.Counts(item.EvidenceType, isLinked: core.LinkedAt is not null)))
            signals.Add(RiskSignals.NoPhoneMatch);
        if (core.DuplicateAcknowledgedAt is not null) signals.Add(RiskSignals.DuplicateDismissed);
        if (otherClaims.Any(claim => claim.Status == ClaimStatuses.Rejected)) signals.Add(RiskSignals.EarlierRejection);
        if (evidence.Any(item => item.GeotagBand == GeotagBandCodes.BeyondFar)) signals.Add(RiskSignals.GeotagFar);
        if (core.HasShop && evidence.All(item => item.EvidenceType != EvidenceTypes.StorefrontPhoto))
            signals.Add(RiskSignals.ShopWithoutPhoto);
        return signals;
    }
}

/// <summary>A case's rows. A case is made at submit, so its claim always has <c>submitted_at</c>.</summary>
internal sealed record CaseCore(Guid CaseId, string Queue, string CaseStatus, DateTime SlaDueAt, Guid? AssignedTo,
    Guid ClaimId, string ClaimType, string Relationship, string ClaimStatus, string? Note, DateTime SubmittedAt,
    DateTime? DecidedAt, string? DecisionReasonCode, string? DecisionNote, DateTime? WordsDeletedAt, int Version,
    Guid ClaimantId,
    Guid? ConflictGroupId, Guid BusinessId, string BusinessName, string VerificationStatus,
    string PublicationStatus, string ManagementStatus, Guid? BusinessCreatedBy, DateTime BusinessCreatedAt,
    DateTime? DuplicateAcknowledgedAt, string? EscalationReason, DateTime? EscalatedAt, DateTime? LinkedAt,
    Guid? LinkedBy, Guid? DecidedBy, bool HasShop)
{
    public DateTimeOffset SubmittedAtUtc => Utc(SubmittedAt);
    public DateTimeOffset BusinessCreatedAtUtc => Utc(BusinessCreatedAt);
    public bool IsClaimantsDraft => BusinessCreatedBy == ClaimantId && PublicationStatus == "DRAFT";

    public CaseInfoDto CaseInfo(Guid caller, DateTimeOffset now)
    {
        var dueAt = Utc(SlaDueAt);
        return new CaseInfoDto(CaseId, Queue, CaseStatus, dueAt, SlaStates.Of(dueAt, now),
            AssignedTo is { } assignee ? new CaseAssigneeDto(assignee, assignee == caller) : null,
            EscalationReason is { } reason ? new CaseEscalationDto(reason, Utc(EscalatedAt!.Value)) : null,
            Utc(LinkedAt), DecisionBars.Of(caller, Queue, DecidedBy, LinkedBy));
    }

    public CaseClaimDto Claim() => new(ClaimId, ClaimType, Relationship, ClaimStatus, Note, Utc(SubmittedAt),
        Utc(DecidedAt), DecisionReasonCode, DecisionNote, Utc(WordsDeletedAt), Version);

    public CaseBusinessDto Business() => new(BusinessId, BusinessName, VerificationStatus, PublicationStatus,
        ManagementStatus, IsClaimantsDraft, Utc(DuplicateAcknowledgedAt));

    public static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    public static DateTimeOffset? Utc(DateTime? value) => value is { } found ? Utc(found) : null;
}

internal sealed record ConflictRow(Guid ClaimId, Guid ClaimantId, string Status, DateTime? SubmittedAt)
{
    public CaseConflictDto ToDto(IReadOnlyList<StaffUserSummary> people) => new(ClaimId,
        people.Single(person => person.Id == ClaimantId).MaskedPhone, Status, CaseCore.Utc(SubmittedAt));
}

/// <summary>The queries behind a case read, each bounded by one claim, claimant or conflict group.</summary>
internal static class CaseCoreReads
{
    public static Task<CaseCore?> FindAsync(NpgsqlConnection connection, Guid caseId, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<CaseCore>(new CommandDefinition($"""
            SELECT review.id AS caseId, review.queue, review.status AS caseStatus, review.sla_due_at AS slaDueAt,
                   review.assigned_to AS assignedTo, claim.id AS claimId, claim.claim_type AS claimType,
                   claim.relationship, claim.status AS claimStatus, claim.note, claim.submitted_at AS submittedAt,
                   claim.decided_at AS decidedAt, claim.decision_reason_code AS decisionReasonCode,
                   claim.decision_note AS decisionNote, claim.words_deleted_at AS wordsDeletedAt, claim.version,
                   claim.claimant_user_id AS claimantId,
                   claim.conflict_group_id AS conflictGroupId,
                   business.id AS businessId, business.display_name AS businessName,
                   business.verification_status AS verificationStatus,
                   business.publication_status AS publicationStatus,
                   business.management_status AS managementStatus, business.created_by AS businessCreatedBy,
                   business.created_at AS businessCreatedAt,
                   business.duplicate_acknowledged_at AS duplicateAcknowledgedAt,
                   review.escalation_reason AS escalationReason, review.escalated_at AS escalatedAt,
                   review.linked_at AS linkedAt, review.linked_by AS linkedBy, claim.decided_by AS decidedBy,
                   {EvidenceRules.HasShopSql} AS hasShop
            FROM provider.verification_cases review
            JOIN provider.claims claim ON claim.id = review.claim_id
            JOIN provider.businesses business ON business.id = claim.business_id
            WHERE review.id = @caseId
            """, new { caseId }, cancellationToken: ct));

    public static async Task<IReadOnlyList<ConflictRow>> ConflictsAsync(NpgsqlConnection connection, CaseCore core,
        CancellationToken ct) =>
        core.ConflictGroupId is not { } groupId
            ? []
            : (await connection.QueryAsync<ConflictRow>(new CommandDefinition("""
                SELECT id AS claimId, claimant_user_id AS claimantId, status, submitted_at AS submittedAt
                FROM provider.claims
                WHERE conflict_group_id = @groupId AND id <> @claimId
                ORDER BY id
                """, new { groupId, core.ClaimId }, cancellationToken: ct))).ToList();

    public static async Task<IReadOnlyList<CaseEvidenceDto>> EvidenceAsync(NpgsqlConnection connection,
        Guid claimId, CancellationToken ct) =>
        (await connection.QueryAsync<EvidenceRow>(new CommandDefinition("""
            SELECT id, evidence_type AS evidenceType, status,
                   (media_asset_id IS NOT NULL AND purged_at IS NULL) AS hasFile,
                   (reference_ciphertext IS NOT NULL) AS hasReference, (purged_at IS NOT NULL) AS isPurged,
                   created_at AS createdAt, geotag_band AS geotagBand, purge_reason AS purgeReason
            FROM provider.claim_evidence
            WHERE claim_id = @claimId
            ORDER BY created_at, id
            """, new { claimId }, cancellationToken: ct)))
        .Select(row => new CaseEvidenceDto(row.Id, row.EvidenceType, row.Status, row.HasFile, row.HasReference,
            row.IsPurged, CaseCore.Utc(row.CreatedAt), row.GeotagBand, row.PurgeReason)).ToList();

    public static async Task<IReadOnlyList<OtherClaimDto>> OtherClaimsAsync(NpgsqlConnection connection,
        CaseCore core, CancellationToken ct) =>
        (await connection.QueryAsync<(Guid ClaimId, string BusinessName, string Status, DateTime CreatedAt)>(
            new CommandDefinition("""
                SELECT claim.id, business.display_name, claim.status, claim.created_at
                FROM provider.claims claim
                JOIN provider.businesses business ON business.id = claim.business_id
                WHERE claim.claimant_user_id = @claimantId AND claim.id <> @claimId
                ORDER BY claim.id DESC
                LIMIT 50
                """, new { core.ClaimantId, core.ClaimId }, cancellationToken: ct)))
        .Select(row => new OtherClaimDto(row.ClaimId, row.BusinessName, row.Status, CaseCore.Utc(row.CreatedAt)))
        .ToList();

    public static async Task<CaseHistoryDto> HistoryAsync(NpgsqlConnection connection, CaseCore core,
        CancellationToken ct)
    {
        await using var reader = await connection.QueryMultipleAsync(new CommandDefinition("""
            SELECT from_status, to_status, reason_code, actor_user_id, occurred_at
            FROM provider.claim_status_history WHERE claim_id = @claimId ORDER BY occurred_at, id;
            SELECT note, cardinality(evidence_ids), created_at
            FROM provider.claim_responses WHERE claim_id = @claimId ORDER BY created_at, id;
            SELECT reason, status, created_at, evidence_ids
            FROM provider.claim_appeals WHERE claim_id = @claimId ORDER BY created_at, id;
            SELECT note, author_user_id, created_at
            FROM provider.verification_case_notes WHERE case_id = @caseId ORDER BY created_at, id;
            """, new { core.ClaimId, core.CaseId }, cancellationToken: ct));
        var moves = (await reader.ReadAsync<(string? From, string To, string? Reason, Guid? Actor, DateTime At)>())
            .Select(row => new CaseMoveDto(row.From, row.To, row.Reason,
                row.Actor is { } actor && actor != core.ClaimantId, CaseCore.Utc(row.At))).ToList();
        var responses = (await reader.ReadAsync<(string? Note, int EvidenceCount, DateTime At)>())
            .Select(row => new CaseResponseDto(row.Note, row.EvidenceCount, CaseCore.Utc(row.At))).ToList();
        var appeals = (await reader.ReadAsync<(string? Reason, string Status, DateTime At, Guid[] EvidenceIds)>())
            .Select(row => new CaseAppealDto(row.Reason, row.Status, CaseCore.Utc(row.At), row.EvidenceIds)).ToList();
        var staffNotes = (await reader.ReadAsync<(string? Note, Guid Author, DateTime At)>())
            .Select(row => new StaffNoteDto(row.Note, row.Author, CaseCore.Utc(row.At))).ToList();
        return new CaseHistoryDto(moves, responses, appeals, staffNotes);
    }

    private sealed record EvidenceRow(Guid Id, string EvidenceType, string Status, bool HasFile, bool HasReference,
        bool IsPurged, DateTime CreatedAt, string? GeotagBand, string? PurgeReason);
}
