using System.Text;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Support;

/// <summary>
/// The staff grievance queue (API-90.21, OPS-01.7; design §4, §10): the list, oldest resolve date first, and one ticket
/// with its history. Reading a ticket's text is refused to a staff member with a conflict of interest
/// (<see cref="GrievanceConflicts"/>);
/// the contacts are masked here and unmasked only by <see cref="GrievanceContactReveal"/>.
/// </summary>
internal sealed class StaffGrievanceQueue(
    IDbConnectionFactory database, IClock clock, GrievanceConflicts conflicts, FieldEncryptor encryptor)
{
    public const int DefaultPageSize = 25;
    public const int MaximumPageSize = 100;

    private static readonly Error InvalidCursor = new(ErrorCodes.InvalidCursor, "The cursor is not valid.", 400);

    public async Task<Result<Page<GrievanceSummaryDto>>> ListAsync(GrievanceQuery query, CancellationToken ct)
    {
        if (query.Status is { } status && !GrievanceValues.Statuses.Contains(status))
            return Result<Page<GrievanceSummaryDto>>.Fail(StaffGrievanceErrors.Invalid("status is not a status."));
        if (query.Limit is < 1 or > MaximumPageSize)
            return Result<Page<GrievanceSummaryDto>>.Fail(
                StaffGrievanceErrors.Invalid($"limit must be 1–{MaximumPageSize}."));
        var after = query.Cursor is null ? null : CursorOf(query.Cursor);
        if (query.Cursor is not null && after is null) return Result<Page<GrievanceSummaryDto>>.Fail(InvalidCursor);

        var limit = query.Limit ?? DefaultPageSize;
        var now = clock.UtcNow;
        await using var connection = await database.OpenAsync(ct);
        var rows = (await connection.QueryAsync<GrievanceRow>(new CommandDefinition($"""
            SELECT {GrievanceRow.Columns} FROM support.grievances
            WHERE (@status::text IS NULL OR status = @status)
              AND (NOT @slaBreach OR (decided_at IS NULL
                   AND (resolve_by < @now OR (acknowledged_at IS NULL AND acknowledge_by < @now))))
              AND (@afterDue::timestamptz IS NULL OR (resolve_by, id) > (@afterDue, @afterId))
            ORDER BY resolve_by, id
            LIMIT @take
            """, new
        {
            query.Status, slaBreach = query.SlaBreach ?? false, now, afterDue = after?.ResolveBy,
            afterId = after?.Id, take = limit + 1
        }, cancellationToken: ct))).ToList();
        var page = rows.Take(limit).Select(row => row.ToSummary(now)).ToList();
        var next = rows.Count > limit ? CursorFor(rows[limit - 1]) : null;
        return Result<Page<GrievanceSummaryDto>>.Ok(new Page<GrievanceSummaryDto>(page, next));
    }

    public async Task<Result<GrievanceDto>> GetAsync(Guid caller, Guid id, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new SupportScope(connection, transaction);
        var row = await connection.QuerySingleOrDefaultAsync<GrievanceRow>(new CommandDefinition(
            $"SELECT {GrievanceRow.Columns} FROM support.grievances WHERE id = @id", new { id }, transaction,
            cancellationToken: ct));
        if (row is null) return Result<GrievanceDto>.Fail(StaffGrievanceErrors.NotFound);
        if (await conflicts.ProblemForAsync(scope, row.Parties, caller, ct) is { } problem)
            return Result<GrievanceDto>.Fail(problem);
        var history = await connection.QueryAsync<HistoryRow>(new CommandDefinition("""
            SELECT from_status AS FromStatus, to_status AS ToStatus, actor_user_id AS ActorUserId, created_at AS At
            FROM support.grievance_history WHERE grievance_id = @id ORDER BY created_at, id
            """, new { id }, transaction, cancellationToken: ct));
        await transaction.CommitAsync(ct);
        return Result<GrievanceDto>.Ok(ToDto(row, history.Select(entry => entry.ToDto()).ToList()));
    }

    private GrievanceDto ToDto(GrievanceRow row, IReadOnlyList<GrievanceHistoryDto> history)
    {
        var contacts = GrievanceSecrets.ContactsOf(encryptor, row);
        return new GrievanceDto(row.ToSummary(clock.UtcNow), row.TargetType, row.TargetId,
            GrievanceSecrets.DescriptionOf(encryptor, row), ContactMasks.Email(contacts.Email),
            ContactMasks.Phone(contacts.Phone), row.UserId is not null, row.ReasonCode,
            GrievanceSecrets.NoteOf(encryptor, row), row.LinkedModerationCaseId, row.PersonalDataRemovedAt is not null,
            history);
    }

    /// <summary>The position after a ticket, opaque to clients: its resolve date and id.</summary>
    private static string CursorFor(GrievanceRow row) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{row.ResolveBy.Ticks}:{row.Id:N}"));

    private static (DateTime ResolveBy, Guid Id)? CursorOf(string cursor)
    {
        try
        {
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split(':');
            return parts.Length == 2 && long.TryParse(parts[0], out var ticks) && Guid.TryParse(parts[1], out var id)
                && ticks >= 0 && ticks <= DateTime.MaxValue.Ticks
                ? (new DateTime(ticks, DateTimeKind.Utc), id)
                : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private sealed record HistoryRow(string? FromStatus, string ToStatus, Guid? ActorUserId, DateTime At)
    {
        public GrievanceHistoryDto ToDto() =>
            new(FromStatus, ToStatus, ActorUserId, new DateTimeOffset(At, TimeSpan.Zero));
    }
}
