using System.Data.Common;
using System.Text;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Trust.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Trust;

/// <summary>
/// The staff's list of report cases and one case (API-90.8; ST-071 design §3, §4). A staff member never sees a case
/// about a business they have a part in: not in the list, and <c>403</c> on the case itself (J10).
/// </summary>
internal sealed class StaffReports(
    IDbConnectionFactory database, IClock clock, ReportOptions options, FieldEncryptor encryptor,
    IBusinessParties parties, IUserBusinesses businesses, IOfferCardSource offerCards)
{
    public const int DefaultPageSize = 25;
    public const int MaximumPageSize = 100;

    /// <summary>The staff console is in English.</summary>
    private const string StaffLocale = "en";

    /// <summary>For a business that isn't there: one such row must not take the whole list away (CS-17).</summary>
    private const string NoName = "A business that is gone";

    /// <summary>Theirs now, with the shop, or closed.</summary>
    private const string ViewStaff = "STAFF";
    private const string ViewShop = "SHOP";
    private const string ViewClosed = "CLOSED";

    public async Task<Result<Page<ReportSummaryDto>>> ListAsync(Guid caller, ReportQuery query, CancellationToken ct)
    {
        if (query.View is not (ViewStaff or ViewShop or ViewClosed))
            return Result<Page<ReportSummaryDto>>.Fail(ReportErrors.Invalid("view must be STAFF, SHOP or CLOSED."));
        if (query.Limit is < 1 or > MaximumPageSize)
            return Result<Page<ReportSummaryDto>>.Fail(ReportErrors.Invalid($"limit must be 1–{MaximumPageSize}."));
        var after = query.Cursor is null ? null : CursorOf(query.Cursor);
        if (query.Cursor is not null && after is null)
            return Result<Page<ReportSummaryDto>>.Fail(ReportErrors.InvalidCursor);

        var limit = query.Limit ?? DefaultPageSize;
        var now = clock.UtcNow;
        // None of these texts comes from the request.
        var (filter, order) = query.View switch
        {
            ViewStaff => ("status = 'OPEN' AND staff_from <= @now", "staff_due_at"),
            ViewShop => ("status = 'OPEN' AND staff_from > @now", "staff_due_at"),
            _ => ("status = 'CLOSED'", "closed_at")
        };
        var (isAfter, direction) = query.View == ViewClosed ? ("<", "DESC") : (">", "ASC");
        await using var connection = await database.OpenAsync(ct);
        var own = await parties.BusinessesOfAsync(connection, null, caller, ct);
        var rows = (await connection.QueryAsync<ReportCaseRow>(new CommandDefinition($"""
            SELECT {ReportCaseRow.Columns} FROM trust.report_cases
            WHERE {filter} AND business_id <> ALL(@own)
              AND (@afterAt::timestamptz IS NULL OR ({order}, id) {isAfter} (@afterAt, @afterId))
            ORDER BY {order} {direction}, id {direction} LIMIT @take
            """, new { now, own = own.ToArray(), afterAt = after?.At, afterId = after?.Id, take = limit + 1 },
            cancellationToken: ct))).ToList();
        var shown = rows.Take(limit).ToList();
        var places = await PlacesAsync(connection, shown, ct);
        var next = rows.Count > limit ? CursorFor(shown[^1]) : null;
        return Result<Page<ReportSummaryDto>>.Ok(new Page<ReportSummaryDto>(
            shown.Select(row => SummaryOf(row, places, now)).ToList(), next));
    }

    /// <summary>How many open cases are the staff's now, and how many are with their shops; the caller's own left out.
    /// </summary>
    public async Task<ReportCountsDto> CountAsync(Guid caller, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var own = await parties.BusinessesOfAsync(connection, null, caller, ct);
        return await connection.QuerySingleAsync<ReportCountsDto>(new CommandDefinition("""
            SELECT count(*) FILTER (WHERE staff_from <= @now)::int AS staff,
                   count(*) FILTER (WHERE staff_from > @now)::int AS shop
            FROM trust.report_cases WHERE status = 'OPEN' AND business_id <> ALL(@own)
            """, new { now = clock.UtcNow, own = own.ToArray() }, cancellationToken: ct));
    }

    public async Task<Result<ReportCaseDto>> GetAsync(Guid caller, Guid id, CancellationToken ct)
    {
        var read = await ReadAsync(caller, id, ct);
        if (read.Value is not { Summary.Offer: { } offer } report) return read;
        // Catalog opens a connection of its own: only once the case's is given back.
        return Result<ReportCaseDto>.Ok(report with
        {
            OfferNow = await offerCards.CardAsync(offer.Id, StaffLocale, ct)
        });
    }

    private async Task<Result<ReportCaseDto>> ReadAsync(Guid caller, Guid id, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<ReportCaseRow>(new CommandDefinition(
            $"SELECT {ReportCaseRow.Columns} FROM trust.report_cases WHERE id = @id", new { id },
            cancellationToken: ct));
        if (row is null) return Result<ReportCaseDto>.Fail(ReportErrors.NotFound);
        if ((await parties.BusinessesOfAsync(connection, null, caller, ct)).Contains(row.BusinessId))
            return Result<ReportCaseDto>.Fail(ReportErrors.ConflictOfInterest);
        var places = await PlacesAsync(connection, [row], ct);
        var target = await ReportTargets.FindAsync(connection, row.BranchId, null, ct);
        var turn = row.Turn;
        return Result<ReportCaseDto>.Ok(new ReportCaseDto(SummaryOf(row, places, clock.UtcNow), row.BusinessId,
            row.BranchId, await ReportedShops.NowAsync(connection, row.BranchId, ct), turn.ShopAnswer,
            turn.ShopAnsweredAt, CanAskShop(row, target), await TextsAsync(connection, id, ct),
            await HistoryAsync(connection, id, ct)));
    }

    /// <summary>
    /// An open case that isn't the staff's alone, whose shop isn't being asked already and has someone to answer.
    /// </summary>
    public static bool CanAskShop(ReportCaseRow row, ReportTarget? target) =>
        row.Turn is { IsOpen: true, IsRoundOpen: false } && !ReportReasons.IsStaffOnly(row.Reason)
        && target is { CanShopAnswer: true };

    /// <summary>What the cases' businesses are called, and where their branches are.</summary>
    private async Task<Places> PlacesAsync(NpgsqlConnection connection, List<ReportCaseRow> rows, CancellationToken ct)
    {
        var businessIds = rows.Select(row => row.BusinessId).Distinct().ToList();
        var names = await businesses.SummariesAsync(connection, null, businessIds, ct);
        return new Places(names.ToDictionary(business => business.Id, business => business.Name),
            await ReportedShops.LocalitiesAsync(connection, rows.Select(row => row.BranchId), ct));
    }

    private ReportSummaryDto SummaryOf(ReportCaseRow row, Places places, DateTimeOffset now)
    {
        var turn = row.Turn;
        return new ReportSummaryDto(row.Id, places.BusinessNames.GetValueOrDefault(row.BusinessId, NoName),
            places.Localities.GetValueOrDefault(row.BranchId), row.Offer, row.Reason, row.People,
            WhyStaffs(row, now), turn.StaffFrom, turn.StaffDueAt, turn.IsOpen && turn.StaffDueAt < now, turn.Outcome,
            turn.ClosedAt, row.Version);
    }

    /// <summary>Why an open case is the staff's now; null while it is with the shop, and once it is closed.</summary>
    private string? WhyStaffs(ReportCaseRow row, DateTimeOffset now)
    {
        var turn = row.Turn;
        if (!turn.IsOpen || turn.StaffFrom > now) return null;
        if (ReportReasons.IsStaffOnly(row.Reason)) return ReportWhys.StaffOnly;
        if (turn.ShopAskedAt is null) return ReportWhys.NobodyToAsk;
        if (turn.ShopAnsweredAt is not { } answeredAt) return ReportWhys.NoAnswer;
        if (turn.IsAskedByStaff || answeredAt > turn.StaffFrom) return ReportWhys.ShopAnswered;
        return row.People >= options.PeopleOutweighingShop ? ReportWhys.PeopleDisagree : ReportWhys.ReportedAgain;
    }

    private async Task<List<ReportTextDto>> TextsAsync(NpgsqlConnection connection, Guid caseId,
        CancellationToken ct) =>
        (await connection.QueryAsync<TextRow>(new CommandDefinition("""
            SELECT id AS Id, details_enc AS DetailsEnc, key_version AS KeyVersion, reported_at AS At
            FROM trust.reports WHERE case_id = @caseId ORDER BY reported_at DESC, id
            """, new { caseId }, cancellationToken: ct)))
        .Select(row => new ReportTextDto(ReportCaseRow.Utc(row.At),
            DecryptedOrNull(row.DetailsEnc, row.KeyVersion, ReportIntake.DetailsOf(row.Id)))).ToList();

    private async Task<List<ReportEventDto>> HistoryAsync(NpgsqlConnection connection, Guid caseId,
        CancellationToken ct) =>
        (await connection.QueryAsync<EventRow>(new CommandDefinition("""
            SELECT id AS Id, kind AS Kind, code AS Code, note_enc AS NoteEnc, key_version AS KeyVersion,
                   created_at AS At
            FROM trust.report_case_events WHERE case_id = @caseId ORDER BY position
            """, new { caseId }, cancellationToken: ct)))
        .Select(row => new ReportEventDto(row.Kind, row.Code,
            DecryptedOrNull(row.NoteEnc, row.KeyVersion, NoteOf(row.Id)), ReportCaseRow.Utc(row.At))).ToList();

    /// <summary>The key version goes with the text: a CHECK keeps the two together (migration 0075).</summary>
    private string? DecryptedOrNull(byte[]? kept, short? keyVersion, string associatedData) =>
        kept is null ? null : encryptor.Decrypt(new EncryptedValue(kept, keyVersion!.Value), associatedData);

    /// <summary>Binds a note to its row and column, so a copied ciphertext fails to decrypt.</summary>
    internal static string NoteOf(Guid eventId) => $"trust.report_case_events:{eventId}:note";

    /// <summary>The position after a case, opaque to clients: the time the list is ordered by, and its id.</summary>
    private static string CursorFor(ReportCaseRow row) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{(row.ClosedAt ?? row.StaffDueAt).Ticks}:{row.Id:N}"));

    private static (DateTime At, Guid Id)? CursorOf(string cursor)
    {
        var bytes = new byte[cursor.Length];
        if (!Convert.TryFromBase64String(cursor, bytes, out var length)) return null;
        var parts = Encoding.UTF8.GetString(bytes, 0, length).Split(':');
        return parts.Length == 2 && long.TryParse(parts[0], out var ticks) && Guid.TryParse(parts[1], out var id)
            && ticks >= 0 && ticks <= DateTime.MaxValue.Ticks
            ? (new DateTime(ticks, DateTimeKind.Utc), id)
            : null;
    }

    private sealed record Places(Dictionary<Guid, string> BusinessNames, Dictionary<Guid, string> Localities);

    private sealed record TextRow(Guid Id, byte[]? DetailsEnc, short? KeyVersion, DateTime At);

    private sealed record EventRow(Guid Id, string Kind, string? Code, byte[]? NoteEnc, short? KeyVersion, DateTime At);
}

/// <summary>Why a case is the staff's, for their list (ST-071 design §6).</summary>
internal static class ReportWhys
{
    public const string StaffOnly = "STAFF_ONLY";
    public const string NobodyToAsk = "NOBODY_TO_ASK";
    public const string NoAnswer = "NO_ANSWER";
    public const string ShopAnswered = "SHOP_ANSWERED";
    public const string PeopleDisagree = "PEOPLE_DISAGREE";
    public const string ReportedAgain = "REPORTED_AGAIN";
}

/// <summary>Trust's answer to Support (DEC-048).</summary>
internal sealed class ReportCases : IReportCases
{
    public Task<bool> ExistsAsync(DbConnection connection, DbTransaction? transaction, Guid caseId,
        CancellationToken ct) =>
        connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT EXISTS (SELECT 1 FROM trust.report_cases WHERE id = @caseId)", new { caseId }, transaction,
            cancellationToken: ct));
}
