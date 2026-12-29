using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>What <see cref="BusinessWebsiteDecider"/> needs besides its database (CS-13).</summary>
public sealed record BusinessWebsiteDependencies(BusinessParties Parties, StaffActors Actors,
    OperationalStatusRecorders Recorders, BranchEventWriter BranchEvents);

/// <summary>What a staff member asks of a business's website: who, which business, and the request.</summary>
public sealed record BusinessWebsiteCommand<TRequest>(Guid Caller, Guid BusinessId, TRequest Request);

/// <summary>
/// Staff decide on a waiting link, or stop showing an approved one (ST-121 design §5, §7; DEC-107). The request is
/// checked first; then, in one transaction, the business row is locked <c>FOR NO KEY UPDATE</c>, as every other write
/// of it, so they run one after the other and can't deadlock (CS-45). Under the lock, in this order: 404 when there is
/// nothing to decide, 403 for a conflict of interest, 409 when it isn't what staff read, and 422 for the approval of
/// a link the rules refuse. Then one UPDATE, <c>BranchUpdated</c> when customers see a change, the audit row and the
/// event, all committed together (CS-47).
/// </summary>
public sealed class BusinessWebsiteDecider(IDbConnectionFactory database, BusinessWebsiteDependencies dependencies)
{
    private const string BusinessAggregate = "Business";

    private const string LockSql = $"""
        SELECT CASE WHEN {BusinessWebsites.WaitsSql} THEN business.website_url END AS waiting,
               business.approved_website_url AS approved, business.website_asked_by AS askedBy,
               {BusinessWebsites.RequestedAtSql} AS requestedAt
        FROM provider.businesses business
        WHERE business.id = @BusinessId AND business.archived_at IS NULL
        FOR NO KEY UPDATE
        """;

    // UPDATE reads the row as it was, so the replaced link is kept for staff before the new one takes its place. Its
    // end is the database's time, as the owner's own save writes it: one clock for one column.
    private const string ApproveSql = """
        UPDATE provider.businesses
        SET previous_website_url = coalesce(approved_website_url, previous_website_url),
            previous_website_ended_at =
              CASE WHEN approved_website_url IS NULL THEN previous_website_ended_at ELSE now() END,
            approved_website_url = website_url, website_asked_at = NULL, website_asked_by = NULL
        WHERE id = @BusinessId
        RETURNING version
        """;

    private const string RejectSql = """
        UPDATE provider.businesses
        SET website_url = approved_website_url, website_asked_at = NULL, website_asked_by = NULL
        WHERE id = @BusinessId
        RETURNING version
        """;

    // Another link the owner asked for meanwhile goes on waiting.
    private const string RemoveSql = """
        UPDATE provider.businesses
        SET previous_website_url = approved_website_url, previous_website_ended_at = now(),
            website_url = CASE WHEN website_url <> approved_website_url THEN website_url END,
            approved_website_url = NULL
        WHERE id = @BusinessId
        RETURNING version
        """;

    /// <summary>Design §5: the waiting link becomes the one customers get, or is dropped.</summary>
    public async Task<Result<WebsiteDecisionDto>> DecideAsync(BusinessWebsiteCommand<WebsiteDecisionRequest> command,
        CancellationToken ct)
    {
        var request = command.Request;
        if (BusinessWebsites.ProblemOf(request) is { } invalid) return Result<WebsiteDecisionDto>.Fail(invalid);
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var write = new WebsiteWrite(connection, transaction, command.Caller, command.BusinessId);
        if (await LockAsync(write, ct) is not { Waiting: { } asked } locked)
            return Result<WebsiteDecisionDto>.Fail(BusinessWebsiteErrors.NotWaiting);
        if (await IsPartyAsync(write, locked, ct))
            return Result<WebsiteDecisionDto>.Fail(BusinessWebsiteErrors.ConflictOfInterest);
        if (asked != request.Website
            || CaseCore.Utc(locked.RequestedAt) != request.RequestedAt.GetValueOrDefault())
            return Result<WebsiteDecisionDto>.Fail(BusinessWebsiteErrors.Changed);
        var isApprove = request.Decision == BusinessWebsites.Approve;
        if (isApprove && WebsiteLink.ProblemOf(asked) is not null)
            return Result<WebsiteDecisionDto>.Fail(BusinessWebsiteErrors.NotAllowed);

        return await ApplyAsync(write, new WebsiteChange(isApprove ? ApproveSql : RejectSql, IsPublic: isApprove,
            isApprove ? AuditActions.BusinessWebsiteApproved : AuditActions.BusinessWebsiteRejected,
            request.Decision!, request.ReasonCode!, request.Note), ct);
    }

    /// <summary>
    /// Design §5: customers stop getting the link; the shop stays. Whatever the business's verification or operational
    /// status, as a link can turn bad under any.
    /// </summary>
    public async Task<Result<WebsiteDecisionDto>> RemoveAsync(BusinessWebsiteCommand<WebsiteRemovalRequest> command,
        CancellationToken ct)
    {
        var request = command.Request;
        if (BusinessWebsites.ProblemOf(request) is { } invalid) return Result<WebsiteDecisionDto>.Fail(invalid);
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var write = new WebsiteWrite(connection, transaction, command.Caller, command.BusinessId);
        if (await LockAsync(write, ct) is not { Approved: { } approved } locked)
            return Result<WebsiteDecisionDto>.Fail(BusinessWebsiteErrors.NotShown);
        if (await IsPartyAsync(write, locked, ct))
            return Result<WebsiteDecisionDto>.Fail(BusinessWebsiteErrors.ConflictOfInterest);
        if (approved != request.Website) return Result<WebsiteDecisionDto>.Fail(BusinessWebsiteErrors.Changed);

        return await ApplyAsync(write, new WebsiteChange(RemoveSql, IsPublic: true,
            AuditActions.BusinessWebsiteRemoved, BusinessWebsiteOutcomes.Remove, request.ReasonCode!, request.Note),
            ct);
    }

    private static Task<LockedWebsite?> LockAsync(WebsiteWrite write, CancellationToken ct) =>
        write.Connection.QuerySingleOrDefaultAsync<LockedWebsite>(new CommandDefinition(LockSql,
            new { write.BusinessId }, write.Transaction, cancellationToken: ct));

    private async Task<bool> IsPartyAsync(WebsiteWrite write, LockedWebsite locked, CancellationToken ct) =>
        locked.AskedBy == write.Caller
        || await dependencies.Parties.IsPartyAsync(write.Connection, write.Transaction, write.Caller,
            write.BusinessId, ct);

    /// <summary>
    /// The write and what goes with it, committed together. The audit row (ARC-05, MODERATION) has the reason and the
    /// note, masked by its writer; the event is for ST-070's message to the owner. Neither holds the link.
    /// </summary>
    private async Task<Result<WebsiteDecisionDto>> ApplyAsync(WebsiteWrite write, WebsiteChange change,
        CancellationToken ct)
    {
        var (connection, transaction, caller, businessId) = write;
        var version = await connection.QuerySingleAsync<int>(new CommandDefinition(change.Sql,
            new { write.BusinessId }, transaction, cancellationToken: ct));
        if (change.IsPublic)
            await dependencies.BranchEvents.WritePublishedBranchesAsync(connection, transaction, businessId, caller,
                ct);
        var recorders = dependencies.Recorders;
        var correlationId = recorders.Actors.CurrentCorrelationId();
        var actor = await dependencies.Actors.CurrentAsync(connection, transaction, caller, ct);
        await recorders.Audit.WriteAsync(connection, transaction, new AuditEntry(change.Action,
            AuditCategories.Moderation, AuditTargets.Business, businessId, actor, correlationId)
        {
            BusinessId = businessId, ReasonCode = change.ReasonCode, ReasonText = change.Note
        }, ct);
        await recorders.Outbox.WriteAsync(connection, transaction, ProviderEvents.BusinessWebsiteDecided,
            BusinessAggregate, businessId,
            new BusinessWebsiteDecidedPayload(businessId, change.Outcome, change.ReasonCode), correlationId,
            actorUserId: caller);
        await transaction.CommitAsync(ct);
        return Result<WebsiteDecisionDto>.Ok(new WebsiteDecisionDto(businessId, version));
    }

    private sealed record WebsiteWrite(NpgsqlConnection Connection, NpgsqlTransaction Transaction, Guid Caller,
        Guid BusinessId);

    /// <summary>What is written and recorded, and whether customers see a change.</summary>
    private sealed record WebsiteChange(string Sql, bool IsPublic, string Action, string Outcome, string ReasonCode,
        string? Note);

    /// <summary>The row as locked; <c>Waiting</c> is null unless a link waits for staff.</summary>
    private sealed record LockedWebsite(string? Waiting, string? Approved, Guid? AskedBy, DateTime RequestedAt);
}
