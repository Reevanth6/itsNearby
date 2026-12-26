using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Trust;

/// <summary>
/// The shop's side of reports (API-70.9, API-70.10; ST-071 design §4): what it was asked about, and its answer. It
/// never learns of a possible fraud, "something else", a text or a person (RPT-01.2): <see cref="ShopReportDto"/> has
/// none.
/// </summary>
internal sealed class ShopReports(
    IDbConnectionFactory database, IIdGenerator ids, IClock clock, ReportTurns turns, IProviderRoles roles,
    ICatalogBranchAccess branches)
{
    private const int MaximumListed = 50;

    /// <summary>An open round: the shop was asked and hasn't answered.</summary>
    private const string IsAsked = "status = 'OPEN' AND shop_asked_at IS NOT NULL AND shop_answered_at IS NULL";

    /// <summary>The open rounds on the branches the caller may edit; nothing for anyone else.</summary>
    public async Task<IReadOnlyList<ShopReportDto>> ListAsync(Guid caller, Guid businessId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        if ((await roles.RolesOnAsync(connection, null, caller, businessId, ct)).Count == 0) return [];
        var rows = (await connection.QueryAsync<ReportCaseRow>(new CommandDefinition($"""
            SELECT {ReportCaseRow.Columns} FROM trust.report_cases WHERE business_id = @businessId AND {IsAsked}
            ORDER BY staff_from, id LIMIT @most
            """, new { businessId, most = MaximumListed }, cancellationToken: ct))).ToList();
        var editable = await EditableAsync(connection, caller, rows.Select(row => row.BranchId).Distinct(), ct);
        var shown = rows.Where(row => editable.Contains(row.BranchId)).ToList();
        var phones = await PhonesAsync(connection, shown, ct);
        return shown.Select(row => new ShopReportDto(row.Id, row.BranchId, row.Offer, row.Reason, row.People,
            IndiaWeek.LocalDate(ReportCaseRow.Utc(row.LastReportedAt)), ReportCaseRow.Utc(row.StaffFrom),
            row.Reason == ReportReasons.WrongPhone ? phones.GetValueOrDefault(row.BranchId) : null, row.Version))
            .ToList();
    }

    /// <summary>
    /// Answers the open round once. The branch is locked as every Provider write locks it, then the case; null when it
    /// is written.
    /// </summary>
    public async Task<Error?> AnswerAsync(Guid caller, Guid id, int version, ShopAnswerRequest request,
        CancellationToken ct)
    {
        if (request.Answer is not (ReportAnswers.Fixed or ReportAnswers.Right))
            return ReportErrors.Invalid("answer must be FIXED or RIGHT.");
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new ReportScope(connection, transaction);
        // A case the shop was never asked about doesn't exist for it.
        var branchId = await scope.ReadAsync<Guid?>(
            "SELECT branch_id FROM trust.report_cases WHERE id = @id AND shop_asked_at IS NOT NULL", new { id }, ct);
        if (branchId is null) return ReportErrors.NotFound;
        var branch = await branches.LockAsync(connection, transaction, caller, branchId.Value,
            ProviderPermissions.BranchProfileEdit, ct);
        if (branch is null) return ReportErrors.NotFound;
        if (branch.IsSuspended)
            return new Error(ErrorCodes.InvalidStateTransition, ProviderRefusals.Suspended, 422);
        // It is there: a case goes only two years after it closed.
        var row = (await scope.ReadAsync<ReportCaseRow>(
            $"SELECT {ReportCaseRow.Columns} FROM trust.report_cases WHERE id = @id FOR UPDATE", new { id }, ct))!;
        if (!row.Turn.IsOpen) return ReportErrors.Closed;
        if (!row.Turn.IsRoundOpen) return ReportErrors.AlreadyAnswered;
        if (row.Version != version) return ReportErrors.VersionConflict;
        var now = clock.UtcNow;
        await scope.SaveTurnAsync(id, turns.Answer(row.Turn, row.Reason, request.Answer, row.People, now), ct);
        await scope.WriteEventAsync(new ReportEvent(ids.NewId(), id, ReportEvents.ShopAnswered, now)
        {
            Code = request.Answer
        }, ct);
        await transaction.CommitAsync(ct);
        return null;
    }

    private async Task<HashSet<Guid>> EditableAsync(NpgsqlConnection connection, Guid caller,
        IEnumerable<Guid> branchIds, CancellationToken ct)
    {
        var editable = new HashSet<Guid>();
        foreach (var branchId in branchIds)
        {
            var branch = await branches.CheckAsync(connection, caller, branchId, ProviderPermissions.BranchProfileEdit,
                ct);
            if (branch is { IsSuspended: false }) editable.Add(branchId);
        }
        return editable;
    }

    /// <summary>The phone customers see now, for the shops told that theirs is wrong.</summary>
    private static async Task<Dictionary<Guid, string>> PhonesAsync(NpgsqlConnection connection,
        List<ReportCaseRow> shown, CancellationToken ct)
    {
        var branchIds = shown.Where(row => row.Reason == ReportReasons.WrongPhone).Select(row => row.BranchId)
            .ToArray();
        if (branchIds.Length == 0) return [];
        var phones = await connection.QueryAsync<(Guid BranchId, string? Phone)>(new CommandDefinition($"""
            SELECT branch.branch_id, {ReportedShops.PhoneOf} FROM provider.v_public_branches branch
            WHERE branch.branch_id = ANY(@branchIds)
            """, new { branchIds }, cancellationToken: ct));
        return phones.Where(row => row.Phone is not null).ToDictionary(row => row.BranchId, row => row.Phone!);
    }
}
