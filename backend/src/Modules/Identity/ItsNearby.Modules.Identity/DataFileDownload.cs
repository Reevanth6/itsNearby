using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// DEC-008: the signed-in owner downloads their file (JSON) until it expires, opened only here (ST-115 design §4). 409
/// while it is still being prepared; 404 for another user's id, an unknown id, a deletion request or an expired file
/// (API-04.2). ST-115, S-2: the browser that confirmed it with a code needs no other for a while. Any other session, or
/// that one later, spends a new DATA_EXPORT grant, else 403: an open browser alone doesn't give the file away.
/// </summary>
public sealed class DataFileDownload(IDbConnectionFactory database, IClock clock, IStepUpGrants stepUpGrants,
    PrivacyOptions privacy, IAuditLog audit, IAuditActors actors, FieldEncryptor encryptor)
{
    public async Task<Outcome<string>> ReadAsync(SignedInSession caller, Guid requestId, string? stepUpToken,
        CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new DbScope(connection, transaction);
        if (await UserAccounts.LiveSessionAsync(scope, caller, ct) is null)
            return Outcome<string>.Fail(IdentityErrors.SessionInvalid);
        var file = await StoredFileAsync(scope, caller, requestId, ct);
        // Processing runs in one transaction (DeletionRequestProcessor), so PROCESSING is never visible here.
        if (file is not { IsThere: true })
            return Outcome<string>.Fail(file?.Status == DeletionStatuses.Requested
                ? IdentityErrors.ExportNotReady
                : IdentityErrors.ExportNotFound);
        if (!file.IsConfirmed)
        {
            if (!await stepUpGrants.TryConsumeAsync(caller.SessionId, StepUpPurposes.DataExport, stepUpToken,
                    transaction, ct))
                return Outcome<string>.Fail(IdentityErrors.StepUpRequired);
            await DeletionRequestService.ConfirmAsync(scope, requestId, caller.SessionId, clock.UtcNow, ct);
        }
        await audit.WriteAsync(connection, transaction, new AuditEntry(AuditActions.DataExportDownloaded,
            AuditCategories.Privacy, AuditTargets.DeletionRequest, requestId, actors.CurrentUser(caller.UserId),
            actors.CurrentCorrelationId()), ct);
        var content = ContentOf(file, requestId);
        await transaction.CommitAsync(ct);
        return Outcome<string>.Ok(content);
    }

    private Task<StoredFile?> StoredFileAsync(DbScope scope, SignedInSession caller, Guid requestId,
        CancellationToken ct) =>
        scope.Connection.QuerySingleOrDefaultAsync<StoredFile>(new CommandDefinition("""
            SELECT r.status, e.request_id IS NOT NULL AS isThere, e.content::text AS clearContent,
                   e.content_ciphertext AS ciphertext, e.key_version AS keyVersion,
                   coalesce(r.confirmed_at > @freeSince AND r.confirmed_family_id =
                     (SELECT refresh_family_id FROM identity.sessions WHERE id = @sessionId), false) AS isConfirmed
            FROM identity.deletion_requests r
            LEFT JOIN identity.data_exports e ON e.request_id = r.id AND e.expires_at > @now
            WHERE r.id = @requestId AND r.user_id = @userId AND r.kind = @dataExport
            """, new
        {
            requestId, userId = caller.UserId, sessionId = caller.SessionId, now = clock.UtcNow,
            freeSince = clock.UtcNow.AddMinutes(-privacy.DownloadWithoutCodeMinutes),
            dataExport = DeletionKinds.DataExport
        }, scope.Transaction, cancellationToken: ct));

    /// <summary>
    /// The file, opened. TODO(R0, ST-115): once no file of the release before migration 0076 is left (they live 7
    /// days), drop <c>data_exports.content</c> and the clear answer with it.
    /// </summary>
    private string ContentOf(StoredFile file, Guid requestId) =>
        file is { Ciphertext: { } ciphertext, KeyVersion: { } keyVersion }
            ? encryptor.Decrypt(new EncryptedValue(ciphertext, keyVersion), DataFileSeal.AssociatedData(requestId))
            : file.ClearContent!;

    private sealed record StoredFile(string Status, bool IsThere, string? ClearContent, byte[]? Ciphertext,
        short? KeyVersion, bool IsConfirmed);
}
