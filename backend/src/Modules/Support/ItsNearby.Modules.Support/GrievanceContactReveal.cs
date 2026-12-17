using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Support;

/// <summary>
/// Unmasks a ticket's contacts for one staff member (design §10, security S-8): only the staff member holding the
/// ticket (DEC-048), with a reason, audited as <c>GRIEVANCE_CONTACT_REVEALED</c>, never for a ticket they have a
/// conflict of interest on, and at most <see cref="GrievanceOptions.ContactRevealsPerStaffPerHour"/> an hour. The
/// row is locked, so a reassignment can't pass the holder check mid-reveal; then the count is taken under the staff
/// member's advisory lock, so two tabs can't both take the last reveal of the hour (CS-46); rows a day old are
/// deleted here.
/// </summary>
internal sealed class GrievanceContactReveal(
    IDbConnectionFactory database, IIdGenerator ids, IClock clock, GrievanceOptions options,
    GrievanceConflicts conflicts, FieldEncryptor encryptor, IAuditLog audit, IAuditActors actors,
    GrievanceMetrics metrics, ILogger<GrievanceContactReveal> logger)
{
    private const int MinReasonLength = 10;
    private const int MaxReasonLength = 500;

    public async Task<Result<GrievanceContactDto>> RevealAsync(Guid caller, Guid id, RevealContactRequest request,
        CancellationToken ct)
    {
        var reason = request.Reason?.Trim() ?? "";
        if (reason.Length is < MinReasonLength or > MaxReasonLength)
            return Result<GrievanceContactDto>.Fail(StaffGrievanceErrors.Invalid(
                $"reason must be {MinReasonLength}–{MaxReasonLength} characters."));
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new SupportScope(connection, transaction);
        var row = await connection.QuerySingleOrDefaultAsync<GrievanceRow>(new CommandDefinition(
            $"SELECT {GrievanceRow.Columns} FROM support.grievances WHERE id = @id FOR UPDATE", new { id },
            transaction, cancellationToken: ct));
        if (row is null) return Result<GrievanceContactDto>.Fail(StaffGrievanceErrors.NotFound);
        if (await conflicts.ProblemForAsync(scope, row.Parties, caller, ct) is { } conflict)
            return Result<GrievanceContactDto>.Fail(conflict);
        if (row.PersonalDataRemovedAt is not null)
            return Result<GrievanceContactDto>.Fail(StaffGrievanceErrors.PersonalDataRemoved);
        if (row.AssignedTo != caller)
            return Result<GrievanceContactDto>.Fail(StaffGrievanceErrors.NotHeldByCaller);
        if (!await TakeRevealAsync(scope, caller, id, ct))
        {
            // S-8, C-6: bulk reading is noticed while it happens. The staff id only, never a contact.
            logger.LogError("Grievance contact reveals refused at the hourly limit for staff {StaffUserId}", caller);
            metrics.RecordRevealRefused();
            return Result<GrievanceContactDto>.Fail(StaffGrievanceErrors.TooManyReveals);
        }
        await audit.WriteAsync(connection, transaction, new AuditEntry(AuditActions.GrievanceContactRevealed,
            AuditCategories.Privacy, AuditTargets.Grievance, id, actors.CurrentUser(caller),
            actors.CurrentCorrelationId())
        { ReasonText = reason }, ct);
        await transaction.CommitAsync(ct);
        return Result<GrievanceContactDto>.Ok(GrievanceSecrets.ContactsOf(encryptor, row));
    }

    private async Task<bool> TakeRevealAsync(SupportScope scope, Guid caller, Guid id, CancellationToken ct)
    {
        var now = clock.UtcNow;
        await scope.Connection.ExecuteAsync(new CommandDefinition("""
            SELECT pg_advisory_xact_lock(hashtextextended('support.grievance-reveal:' || @caller::text, 0));
            DELETE FROM support.grievance_contact_reveals WHERE staff_user_id = @caller AND revealed_at < @dayAgo;
            """, new { caller, dayAgo = now.AddDays(-1) }, scope.Transaction, cancellationToken: ct));
        var revealsInHour = await scope.Connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT count(*)::int FROM support.grievance_contact_reveals
            WHERE staff_user_id = @caller AND revealed_at > @hourAgo
            """, new { caller, hourAgo = now.AddHours(-1) }, scope.Transaction, cancellationToken: ct));
        if (revealsInHour >= options.ContactRevealsPerStaffPerHour) return false;
        await scope.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO support.grievance_contact_reveals (id, grievance_id, staff_user_id, revealed_at)
            VALUES (@revealId, @id, @caller, @now)
            """, new { revealId = ids.NewId(), id, caller, now }, scope.Transaction, cancellationToken: ct));
        return true;
    }
}
