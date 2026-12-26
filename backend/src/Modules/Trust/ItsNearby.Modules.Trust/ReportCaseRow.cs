namespace ItsNearby.Modules.Trust;

/// <summary>A case as <c>trust.report_cases</c> holds it (migration 0075).</summary>
internal sealed record ReportCaseRow
{
    public const string Columns = """
        id AS Id, business_id AS BusinessId, branch_id AS BranchId, offer_id AS OfferId, offer_title AS OfferTitle,
        reason AS Reason, people AS People, last_reported_at AS LastReportedAt, shop_asked_at AS ShopAskedAt,
        is_asked_by_staff AS IsAskedByStaff, shop_answer AS ShopAnswer, shop_answered_at AS ShopAnsweredAt,
        staff_from AS StaffFrom, staff_due_at AS StaffDueAt, outcome AS Outcome, closed_at AS ClosedAt,
        version AS Version
        """;

    public required Guid Id { get; init; }
    public required Guid BusinessId { get; init; }
    public required Guid BranchId { get; init; }
    public Guid? OfferId { get; init; }
    public string? OfferTitle { get; init; }
    public required string Reason { get; init; }
    public required int People { get; init; }
    public required DateTime LastReportedAt { get; init; }
    public DateTime? ShopAskedAt { get; init; }
    public bool IsAskedByStaff { get; init; }
    public string? ShopAnswer { get; init; }
    public DateTime? ShopAnsweredAt { get; init; }
    public required DateTime StaffFrom { get; init; }
    public required DateTime StaffDueAt { get; init; }
    public string? Outcome { get; init; }
    public DateTime? ClosedAt { get; init; }
    public required int Version { get; init; }

    public ReportedOffer? Offer => OfferId is { } id ? new ReportedOffer(id, OfferTitle!) : null;

    public ReportTurn Turn => new(Utc(StaffFrom), Utc(StaffDueAt))
    {
        ShopAskedAt = Utc(ShopAskedAt), IsAskedByStaff = IsAskedByStaff, ShopAnswer = ShopAnswer,
        ShopAnsweredAt = Utc(ShopAnsweredAt), Outcome = Outcome, ClosedAt = Utc(ClosedAt)
    };

    /// <summary>Npgsql reads timestamptz as a UTC DateTime.</summary>
    public static DateTimeOffset Utc(DateTime moment) => new(moment, TimeSpan.Zero);

    private static DateTimeOffset? Utc(DateTime? moment) => moment is { } at ? Utc(at) : null;
}

/// <summary>
/// Writes a case's turn and its history, on a row the caller has locked. The version rises with the turn, not with
/// each report: a person writing in can't make a shop's or a moderator's answer stale (412).
/// </summary>
internal static class ReportCaseWrites
{
    public static Task SaveTurnAsync(this ReportScope scope, Guid caseId, ReportTurn turn, CancellationToken ct) =>
        scope.ExecuteAsync("""
            UPDATE trust.report_cases SET
              status = CASE WHEN @Outcome::text IS NULL THEN 'OPEN' ELSE 'CLOSED' END,
              shop_asked_at = @ShopAskedAt, is_asked_by_staff = @IsAskedByStaff, shop_answer = @ShopAnswer,
              shop_answered_at = @ShopAnsweredAt, staff_from = @StaffFrom, staff_due_at = @StaffDueAt,
              outcome = @Outcome, closed_at = @ClosedAt, version = version + 1
            WHERE id = @caseId
            """, new
        {
            caseId, turn.ShopAskedAt, turn.IsAskedByStaff, turn.ShopAnswer, turn.ShopAnsweredAt, turn.StaffFrom,
            turn.StaffDueAt, turn.Outcome, turn.ClosedAt
        }, ct);

    public static Task WriteEventAsync(this ReportScope scope, ReportEvent happened, CancellationToken ct) =>
        scope.ExecuteAsync("""
            INSERT INTO trust.report_case_events (id, case_id, kind, code, note_enc, key_version, created_at)
            VALUES (@Id, @CaseId, @Kind, @Code, @NoteEnc, @KeyVersion, @At)
            """, happened, ct);
}

/// <summary>One line of a case's history. No one is named: the audit log names staff.</summary>
internal sealed record ReportEvent(Guid Id, Guid CaseId, string Kind, DateTimeOffset At)
{
    public string? Code { get; init; }
    public byte[]? NoteEnc { get; init; }
    public short? KeyVersion { get; init; }
}
