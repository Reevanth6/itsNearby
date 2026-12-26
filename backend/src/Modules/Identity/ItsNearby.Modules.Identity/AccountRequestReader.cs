using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// What the "Your data" page reads (ST-115 design §3): the person's own requests, so a file is found again while it can
/// be downloaded, and what closing the account would do to their businesses (V2-LIF-01.2). Both check that the session
/// is still live, as every /v1/me read does.
/// </summary>
public sealed class AccountRequestReader(IDbConnectionFactory database, IClock clock, IAccountClosurePreview closure)
{
    private const int MaxRequests = 10;

    /// <summary>
    /// GET /v1/me/deletion-requests, newest first. A file's id only while it is there: a finished request's id is
    /// of no use, and a deletion's never is.
    /// </summary>
    public async Task<Outcome<AccountRequestsDto>> RequestsAsync(SignedInSession caller, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        if (await UserAccounts.LiveSessionAsync(new DbScope(connection, transaction), caller, ct) is null)
            return Outcome<AccountRequestsDto>.Fail(IdentityErrors.SessionInvalid);
        var rows = await connection.QueryAsync<RequestRow>(new CommandDefinition("""
            SELECT request.kind, request.status, request.created_at AS requestedAt, file.request_id AS fileId,
                   file.expires_at AS readyUntil
            FROM identity.deletion_requests request
            LEFT JOIN identity.data_exports file ON file.request_id = request.id AND file.expires_at > @now
            WHERE request.user_id = @UserId
            ORDER BY request.created_at DESC, request.id DESC
            LIMIT @MaxRequests
            """, new { caller.UserId, now = clock.UtcNow, MaxRequests }, transaction, cancellationToken: ct));
        return Outcome<AccountRequestsDto>.Ok(new AccountRequestsDto(rows.Select(row => new AccountRequestDto(row.Kind,
            row.Status, Utc(row.RequestedAt), row.FileId, row.ReadyUntil is { } until ? Utc(until) : null)).ToList()));
    }

    /// <summary>GET /v1/me/account-closure.</summary>
    public async Task<Outcome<AccountClosureDto>> ClosureAsync(SignedInSession caller, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        return await UserAccounts.LiveSessionAsync(new DbScope(connection, transaction), caller, ct) is null
            ? Outcome<AccountClosureDto>.Fail(IdentityErrors.SessionInvalid)
            : Outcome<AccountClosureDto>.Ok(new AccountClosureDto(
                await closure.BusinessesOfAsync(connection, transaction, caller.UserId, ct)));
    }

    private static DateTimeOffset Utc(DateTime time) => new(DateTime.SpecifyKind(time, DateTimeKind.Utc));

    private sealed record RequestRow(string Kind, string Status, DateTime RequestedAt, Guid? FileId,
        DateTime? ReadyUntil);
}
