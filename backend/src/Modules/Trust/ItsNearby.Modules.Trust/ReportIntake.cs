using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Trust;

/// <summary>What became of a report: taken, or refused with the reason and when to try again.</summary>
internal sealed record ReportTaken(bool IsShopAsked, Error? Error = null, TimeSpan? RetryAfter = null);

/// <summary>
/// Takes a report (API-70.7; ST-071 design §2 to §5). In one transaction, once the shop is known to be public: the
/// caller's limits, the case under a lock of its subject, the person's report, and the row the limits count. Reads no
/// session: nobody's account is ever part of a report. Locks: device, address, subject, case; never a Provider row
/// (CS-45).
/// </summary>
internal sealed class ReportIntake(
    IDbConnectionFactory database, IIdGenerator ids, IClock clock, ReportOptions options, ReportTurns turns,
    ReportLimits limits, ReportMetrics metrics, FieldEncryptor encryptor, GuestKeys guestKeys)
{
    public async Task<ReportTaken> TakeAsync(ValidReport report, ReportCaller caller, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var target = await ReportTargets.FindAsync(connection, report.BranchId, report.OfferId, ct);
        if (target is null) return new ReportTaken(false, ReportErrors.TargetNotFound);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new ReportScope(connection, transaction);
        var now = clock.UtcNow;
        var isFraud = report.Reason == ReportReasons.Suspicious;
        var hit = await limits.ReachedAsync(scope, caller, isFraud, now, ct)
            ?? await FileAsync(scope, new Filing(report, target, caller, now), ct);
        if (hit is not null)
        {
            metrics.RecordRefused(hit.Limit);
            return new ReportTaken(false, ReportErrors.RateLimited, hit.Wait);
        }
        await scope.ExecuteAsync("""
            INSERT INTO trust.report_attempts (id, device_key, network_key, is_fraud, created_at)
            VALUES (@id, @DeviceKey, @NetworkKey, @isFraud, @now)
            """, new { id = ids.NewId(), caller.DeviceKey, caller.NetworkKey, isFraud, now }, ct);
        await transaction.CommitAsync(ct);
        return new ReportTaken(!ReportReasons.IsStaffOnly(report.Reason) && target.CanShopAnswer);
    }

    private sealed record Filing(ValidReport Report, ReportTarget Target, ReportCaller Caller, DateTimeOffset Now)
    {
        public Guid SubjectId => Report.OfferId ?? Report.BranchId;
    }

    /// <summary>Joins the subject's case, opens it again, or starts one; a limit when the branch has had its
    /// day's.</summary>
    private async Task<ReportLimitHit?> FileAsync(ReportScope scope, Filing filing, CancellationToken ct)
    {
        await scope.LockAsync($"trust.report:subject:{filing.SubjectId}:{filing.Report.Reason}", ct);
        // The latest one decides: a new case starts only when the one before can't take another report.
        var latest = await scope.ReadAsync<ReportCaseRow>($"""
            SELECT {ReportCaseRow.Columns} FROM trust.report_cases
            WHERE subject_id = @SubjectId AND reason = @Reason
            ORDER BY created_at DESC, id DESC LIMIT 1 FOR UPDATE
            """, new { filing.SubjectId, filing.Report.Reason }, ct);
        if (latest is null || !(latest.Turn.IsOpen || turns.CanReopen(latest.Turn, filing.Now)))
            return await StartAsync(scope, filing, ct);
        var isNewPerson = await AddAsync(scope, latest.Id, filing, ct);
        var people = latest.People + (isNewPerson ? 1 : 0);
        await scope.ExecuteAsync(
            "UPDATE trust.report_cases SET people = @people, last_reported_at = @Now WHERE id = @Id",
            new { people, filing.Now, latest.Id }, ct);
        if (latest.Turn.IsOpen) return null;
        var turn = turns.Reopen(latest.Turn, latest.Reason,
            new ReopenedBy(isNewPerson, people, filing.Target.CanShopAnswer), filing.Now);
        await scope.SaveTurnAsync(latest.Id, turn, ct);
        await scope.WriteEventAsync(EventOf(latest.Id, ReportEvents.Reopened, filing.Now), ct);
        if (turn.IsRoundOpen) await scope.WriteEventAsync(EventOf(latest.Id, ReportEvents.ShopAsked, filing.Now), ct);
        return null;
    }

    private async Task<ReportLimitHit?> StartAsync(ReportScope scope, Filing filing, CancellationToken ct)
    {
        var (report, target, _, now) = filing;
        if (await limits.BranchReachedAsync(scope, report.BranchId, ReportReasons.IsStaffOnly(report.Reason), now, ct)
            is { } hit)
            return hit;
        var id = ids.NewId();
        var turn = turns.Start(report.Reason, target.CanShopAnswer, now);
        await scope.ExecuteAsync("""
            INSERT INTO trust.report_cases (id, business_id, branch_id, offer_id, offer_title, reason, people,
                last_reported_at, shop_asked_at, staff_from, staff_due_at, created_at)
            VALUES (@id, @BusinessId, @BranchId, @OfferId, @OfferTitle, @Reason, 1, @now, @ShopAskedAt, @StaffFrom,
                @StaffDueAt, @now)
            """, new
        {
            id, target.BusinessId, report.BranchId, report.OfferId, target.OfferTitle, report.Reason, now,
            turn.ShopAskedAt, turn.StaffFrom, turn.StaffDueAt
        }, ct);
        await AddAsync(scope, id, filing, ct);
        if (turn.IsRoundOpen) await scope.WriteEventAsync(EventOf(id, ReportEvents.ShopAsked, now), ct);
        return null;
    }

    private ReportEvent EventOf(Guid caseId, string kind, DateTimeOffset now) => new(ids.NewId(), caseId, kind, now);

    /// <summary>
    /// Writes the person's report into the case, whose row or subject is locked; whether they are someone new to it.
    /// The same device's words replace its earlier ones. Someone at an address already in the case isn't new
    /// (RPT-02.1), and neither is anyone once the case stores all it may.
    /// </summary>
    private async Task<bool> AddAsync(ReportScope scope, Guid caseId, Filing filing, CancellationToken ct)
    {
        var networkKey = filing.Caller.NetworkKey is { } network ? guestKeys.Within(CaseScope(caseId), network) : null;
        var reporterKey = filing.Caller.DeviceKey is { } device
            ? guestKeys.Within(CaseScope(caseId), device)
            : networkKey;
        var known = await scope.ReadAsync<KnownPeople>("""
            SELECT (SELECT id FROM trust.reports WHERE case_id = @caseId AND reporter_key = @reporterKey) AS OwnId,
                   EXISTS (SELECT 1 FROM trust.reports WHERE case_id = @caseId AND network_key = @networkKey)
                     AS IsNetworkKnown,
                   (SELECT count(*)::int FROM trust.reports WHERE case_id = @caseId) AS Stored
            """, new { caseId, reporterKey, networkKey }, ct);
        if (known!.OwnId is null && known.Stored >= options.StoredPerCase) return false;
        var id = known.OwnId ?? ids.NewId();
        var text = filing.Report.Details is { } details ? encryptor.Encrypt(details, DetailsOf(id)) : null;
        await scope.ExecuteAsync("""
            INSERT INTO trust.reports (id, case_id, reporter_key, network_key, details_enc, key_version, reported_at)
            VALUES (@id, @caseId, @reporterKey, @networkKey, @text, @keyVersion, @Now)
            ON CONFLICT (id) DO UPDATE SET
              details_enc = COALESCE(EXCLUDED.details_enc, reports.details_enc),
              key_version = COALESCE(EXCLUDED.key_version, reports.key_version),
              network_key = EXCLUDED.network_key, reported_at = EXCLUDED.reported_at
            """, new
        {
            id, caseId, reporterKey, networkKey, text = text?.Ciphertext, keyVersion = text?.KeyVersion, filing.Now
        }, ct);
        return known.OwnId is null && !known.IsNetworkKnown;
    }

    private sealed record KnownPeople(Guid? OwnId, bool IsNetworkKnown, int Stored);

    private static string CaseScope(Guid caseId) => $"report-case:{caseId}";

    /// <summary>Binds a text to its row and column, so a copied ciphertext fails to decrypt.</summary>
    internal static string DetailsOf(Guid reportId) => $"trust.reports:{reportId}:details";
}
