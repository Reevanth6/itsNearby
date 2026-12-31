using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The claims of a person's file (ID-05.3, DEC-092; ST-115 design §4). What a claim's own page shows, from the page's
/// own read, so the file can't say more about a decision than the page does (DEC-068; security review ST-115 S-6);
/// what our staff wrote to the person, a decision's words and a question's apart, also once the page has gone on to
/// the next step (BUG-045); and what the person gave us: their notes, replies, appeals and the reference number. Of a
/// paper its kind and dates.
/// Never our staff's notes, the risk marks, the queue or who decided (DEC-092 item 2). A closed claim says until when
/// its words are kept, and one whose words are gone, since when (DEC-099). What they prepared for the listing is there
/// while it is kept, whatever the claim's status (ST-119 design §4.6).
/// </summary>
internal sealed class ClaimsDataPart(ClaimReviewOptions review, FieldEncryptor encryptor) : IPersonalDataPart
{
    public string Section => "claims";

    public async Task<object> ReadAsync(PersonalDataReader reader, CancellationToken ct)
    {
        var person = new { reader.UserId };
        var claims = await reader.ListAsync<ClaimWords>("claims", $"""
            SELECT claim.id AS claimId, claim.note,
                   CASE WHEN {ClaimMessages.IsQuestionSql} THEN NULL ELSE claim.decision_note END AS decisionNote,
                   CASE WHEN {ClaimMessages.IsQuestionSql} THEN claim.decision_note END AS infoRequested,
                   {ClaimRetention.KeepUntilSql} AS wordsKeptUntil, claim.words_deleted_at AS wordsDeletedAt
            FROM provider.claims claim
            WHERE claim.claimant_user_id = @UserId ORDER BY claim.created_at DESC, claim.id DESC
            """, ClaimRetention.Parameters(review,
                new { reader.UserId, questionReasons = ClaimMessages.QuestionReasons() }), ct);
        var replies = (await reader.ListAsync<ReplyRow>("claims.replies", """
            SELECT claim_id AS claimId, note, created_at AS sentAt FROM provider.claim_responses
            WHERE responder_user_id = @UserId ORDER BY created_at DESC, id DESC
            """, person, ct)).ToLookup(reply => reply.ClaimId, reply => new ReplyInFile(reply.Note, reply.SentAt));
        var appeals = (await reader.ListAsync<AppealRow>("claims.appeals", """
            SELECT claim_id AS claimId, reason, status, decision_note AS decisionNote, created_at AS sentAt,
                   decided_at AS decidedAt
            FROM provider.claim_appeals WHERE appellant_user_id = @UserId ORDER BY created_at DESC, id DESC
            """, person, ct)).ToLookup(appeal => appeal.ClaimId, appeal => new AppealInFile(appeal.Reason,
            appeal.Status, appeal.DecisionNote, appeal.SentAt, appeal.DecidedAt));
        var papers = (await reader.ListAsync<PaperRow>("claims.papers", """
            SELECT evidence.id, evidence.claim_id AS claimId, evidence.reference_ciphertext AS reference,
                   evidence.key_version AS keyVersion, evidence.retention_until AS keepUntil,
                   evidence.purged_at AS deletedAt
            FROM provider.claim_evidence evidence
            JOIN provider.claims claim ON claim.id = evidence.claim_id
            WHERE claim.claimant_user_id = @UserId ORDER BY evidence.created_at DESC, evidence.id DESC
            """, person, ct)).ToLookup(paper => paper.ClaimId);
        var listingDrafts = (await reader.ListAsync<ListingDraftRow>("claims.listingDrafts", """
            SELECT draft.claim_id AS claimId, draft.display_name AS displayName, draft.description,
                   draft.website_url AS website, draft.updated_at AS keptAt
            FROM provider.claim_listing_drafts draft
            JOIN provider.claims claim ON claim.id = draft.claim_id
            WHERE claim.claimant_user_id = @UserId ORDER BY draft.updated_at DESC, draft.claim_id DESC
            """, person, ct)).ToDictionary(draft => draft.ClaimId, draft => new ListingDraftInFile(draft.DisplayName,
            draft.Description, draft.Website, draft.KeptAt));

        // One read per claim: at most MaximumOpenClaims are open at once, so the loop stays small.
        var inFile = new List<ClaimInFile>();
        foreach (var claim in claims)
        {
            var page = (await ClaimService.ReadAsync(reader.Connection, reader.Transaction, reader.UserId,
                claim.ClaimId, review, ct))!;
            inFile.Add(new ClaimInFile(page.Target.Name, page.Target.BusinessId, page.ClaimType, page.Relationship,
                page.Status, page.CreatedAt, claim.Note, claim.WordsKeptUntil, claim.WordsDeletedAt,
                page.DecisionReasonCode, claim.DecisionNote, claim.InfoRequested, page.SubmitBy, page.RespondBy,
                page.AppealBy, page.History,
                replies[claim.ClaimId].ToList(), appeals[claim.ClaimId].ToList(),
                papers[claim.ClaimId].Select(paper => PaperInFileOf(paper, page.Evidence)).ToList(),
                listingDrafts.GetValueOrDefault(claim.ClaimId)));
        }
        return inFile;
    }

    private PaperInFile PaperInFileOf(PaperRow paper, IReadOnlyList<ClaimEvidenceDto> onPage)
    {
        var shown = onPage.Single(evidence => evidence.Id == paper.Id);
        return new PaperInFile(shown.EvidenceType, shown.Status, shown.CreatedAt,
            paper.Reference is { } reference && paper.KeyVersion is { } keyVersion
                ? encryptor.Decrypt(new EncryptedValue(reference, keyVersion),
                    ClaimEvidenceService.ReferenceAssociatedData(paper.Id))
                : null,
            paper.KeepUntil, paper.DeletedAt);
    }

    private sealed record ClaimInFile(string Business, Guid BusinessId, string ClaimType, string Relationship,
        string Status, DateTimeOffset StartedAt, string? Note, DateTime? WordsKeptUntil, DateTime? WordsDeletedAt,
        string? DecisionReasonCode, string? DecisionNote, string? InfoRequested, DateTimeOffset? SubmitBy,
        DateTimeOffset? RespondBy, DateTimeOffset? AppealBy,
        IReadOnlyList<ClaimHistoryDto> History, IReadOnlyList<ReplyInFile> Replies,
        IReadOnlyList<AppealInFile> Appeals, IReadOnlyList<PaperInFile> Papers, ListingDraftInFile? ListingDraft);

    private sealed record ListingDraftInFile(string Name, string? Description, string? Website, DateTime KeptAt);

    private sealed record ListingDraftRow(Guid ClaimId, string DisplayName, string? Description, string? Website,
        DateTime KeptAt);

    private sealed record ReplyInFile(string? Note, DateTime SentAt);

    private sealed record AppealInFile(string? Reason, string Status, string? DecisionNote, DateTime SentAt,
        DateTime? DecidedAt);

    private sealed record PaperInFile(string Type, string Status, DateTimeOffset AddedAt, string? Reference,
        DateTime? KeepUntil, DateTime? DeletedAt);

    private sealed record ClaimWords(Guid ClaimId, string? Note, string? DecisionNote, string? InfoRequested,
        DateTime? WordsKeptUntil, DateTime? WordsDeletedAt);

    private sealed record ReplyRow(Guid ClaimId, string? Note, DateTime SentAt);

    private sealed record AppealRow(Guid ClaimId, string? Reason, string Status, string? DecisionNote, DateTime SentAt,
        DateTime? DecidedAt);

    private sealed record PaperRow(Guid Id, Guid ClaimId, byte[]? Reference, short? KeyVersion, DateTime? KeepUntil,
        DateTime? DeletedAt);
}
