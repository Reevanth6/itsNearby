using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Trust;

/// <summary>
/// What staff do with a case (API-90.8; ST-071 design §2, §4): close it, or ask its shop again. Each locks the case's
/// row, checks the conflict of interest, the state and the version read, and writes the turn, the history and the audit
/// entry in one transaction (CS-47, ARC-05). Only the case's row is locked (CS-45).
/// </summary>
internal sealed class StaffReportActions(
    IDbConnectionFactory database, IIdGenerator ids, IClock clock, ReportTurns turns, FieldEncryptor encryptor,
    IBusinessParties parties, IAuditLog audit, IAuditActors actors, StaffReports reports)
{
    /// <summary>With an outcome and, if they like, a note only staff read.</summary>
    public Task<Result<ReportCaseDto>> DecideAsync(Guid caller, Guid id, int version, ReportDecisionRequest request,
        CancellationToken ct)
    {
        if (request.Outcome is null || !ReportOutcomes.OfStaff.Contains(request.Outcome))
            return Task.FromResult(Result<ReportCaseDto>.Fail(
                ReportErrors.Invalid("outcome is not one of the outcomes.")));
        if (!ReportValidation.TryText(request.Note, ReportValidation.MaxNoteLength, out var note))
            return Task.FromResult(Result<ReportCaseDto>.Fail(ReportValidation.NoteInvalid));
        return ActAsync(caller, id, version, async (scope, row, now) =>
        {
            await scope.SaveTurnAsync(id, ReportTurns.Close(row.Turn, request.Outcome, now), ct);
            var eventId = ids.NewId();
            var kept = note is null ? null : encryptor.Encrypt(note, StaffReports.NoteOf(eventId));
            await scope.WriteEventAsync(new ReportEvent(eventId, id, ReportEvents.StaffClosed, now)
            {
                Code = request.Outcome, NoteEnc = kept?.Ciphertext, KeyVersion = kept?.KeyVersion
            }, ct);
            await audit.WriteAsync(scope.Connection, scope.Transaction, EntryOf(row, caller, AuditActions.ReportDecided)
                with
            { ReasonCode = request.Outcome, ReasonText = note }, ct);
            return null;
        }, ct);
    }

    /// <summary>A round of the staff's own: its answer comes back to them, and closes nothing.</summary>
    public Task<Result<ReportCaseDto>> AskShopAsync(Guid caller, Guid id, int version, CancellationToken ct) =>
        ActAsync(caller, id, version, async (scope, row, now) =>
        {
            var target = await ReportTargets.FindAsync(scope.Connection, row.BranchId, null, ct);
            if (!StaffReports.CanAskShop(row, target)) return ReportErrors.ShopCannotBeAsked;
            await scope.SaveTurnAsync(id, turns.AskShop(row.Reason, isByStaff: true, now), ct);
            await scope.WriteEventAsync(new ReportEvent(ids.NewId(), id, ReportEvents.StaffAskedShop, now), ct);
            await audit.WriteAsync(scope.Connection, scope.Transaction,
                EntryOf(row, caller, AuditActions.ReportShopAsked), ct);
            return null;
        }, ct);

    private async Task<Result<ReportCaseDto>> ActAsync(Guid caller, Guid id, int version,
        Func<ReportScope, ReportCaseRow, DateTimeOffset, Task<Error?>> action, CancellationToken ct)
    {
        await using (var connection = await database.OpenAsync(ct))
        {
            await using var transaction = await connection.BeginTransactionAsync(ct);
            var scope = new ReportScope(connection, transaction);
            var row = await scope.ReadAsync<ReportCaseRow>(
                $"SELECT {ReportCaseRow.Columns} FROM trust.report_cases WHERE id = @id FOR UPDATE", new { id }, ct);
            if (row is null) return Result<ReportCaseDto>.Fail(ReportErrors.NotFound);
            if ((await parties.BusinessesOfAsync(connection, transaction, caller, ct)).Contains(row.BusinessId))
                return Result<ReportCaseDto>.Fail(ReportErrors.ConflictOfInterest);
            if (!row.Turn.IsOpen) return Result<ReportCaseDto>.Fail(ReportErrors.Closed);
            if (row.Version != version) return Result<ReportCaseDto>.Fail(ReportErrors.VersionConflict);
            if (await action(scope, row, clock.UtcNow) is { } problem) return Result<ReportCaseDto>.Fail(problem);
            await transaction.CommitAsync(ct);
        }
        return await reports.GetAsync(caller, id, ct);
    }

    private AuditEntry EntryOf(ReportCaseRow row, Guid caller, string action) =>
        new(action, AuditCategories.Moderation, AuditTargets.ReportCase, row.Id, actors.CurrentUser(caller),
            actors.CurrentCorrelationId())
        {
            BusinessId = row.BusinessId, BranchId = row.BranchId
        };
}
