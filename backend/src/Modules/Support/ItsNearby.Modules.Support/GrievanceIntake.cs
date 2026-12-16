using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Support.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Support;

/// <summary>
/// Raises a grievance (LEG-01, API-70.12; ST-080 design §3, §10). In one transaction: the limits
/// (<see cref="GrievanceLimits"/>), the row with its description and contacts encrypted (DB-00.9, S-5), a history row
/// and the <c>GrievanceReceived</c> outbox event (ARC-04.1). The contacts are also kept as keys bound to the ticket
/// number (<see cref="GuestKeys.ContactKeyOf"/>), which the status lookup compares.
/// </summary>
internal sealed class GrievanceIntake(
    IDbConnectionFactory database, IIdGenerator ids, IClock clock, GrievanceOptions options, GrievanceLimits limits,
    FieldEncryptor encryptor, GuestKeys guestKeys, OutboxWriter outbox, TicketNumbers ticketNumbers)
{
    private const string GrievanceAggregate = "Grievance";
    private const string TicketSavepoint = "ticket_number";
    private const string TicketConstraint = "uq_grievance_ticket";
    private const int TicketAttempts = 5;

    public async Task<SupportOutcome<GrievanceReceipt>> RaiseAsync(ValidGrievance grievance, GrievanceCaller caller,
        Guid correlationId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new SupportScope(connection, transaction);
        if (await limits.WaitBeforeNextAsync(scope, caller, ct) is { } wait)
            return SupportOutcome<GrievanceReceipt>.RateLimited(wait);
        var id = ids.NewId();
        var now = clock.UtcNow;
        var receipt = await InsertAsync(scope, id, grievance, caller, now, ct);
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO support.grievance_history (id, grievance_id, from_status, to_status, actor_user_id, created_at)
            VALUES (@historyId, @id, NULL, @status, @actor, @now)
            """, new { historyId = ids.NewId(), id, status = receipt.Status, actor = caller.UserId, now }, transaction,
            cancellationToken: ct));
        await outbox.WriteAsync(connection, transaction, SupportEvents.GrievanceReceived, GrievanceAggregate, id,
            new GrievanceEventPayload(id, receipt.TicketNumber, receipt.Status, Outcome: null), correlationId,
            caller.UserId);
        await transaction.CommitAsync(ct);
        return SupportOutcome<GrievanceReceipt>.Ok(receipt);
    }

    /// <summary>
    /// Inserts under a fresh random number, retried in a savepoint on the rare clash (architect §9 11), so a clash
    /// never aborts the transaction holding the limit locks.
    /// </summary>
    private async Task<GrievanceReceipt> InsertAsync(SupportScope scope, Guid id, ValidGrievance grievance,
        GrievanceCaller caller, DateTimeOffset now, CancellationToken ct)
    {
        var acknowledgeBy = now.AddHours(options.AcknowledgeWithinHours);
        var resolveBy = now.AddDays(options.ResolveWithinDays);
        for (var attempt = 1; ; attempt++)
        {
            var ticketNumber = ticketNumbers.New();
            await scope.Transaction.SaveAsync(TicketSavepoint, ct);
            try
            {
                await scope.Connection.ExecuteAsync(new CommandDefinition(InsertSql,
                    RowOf(id, ticketNumber, grievance, caller, now, acknowledgeBy, resolveBy), scope.Transaction,
                    cancellationToken: ct));
                return new GrievanceReceipt(ticketNumber, GrievanceValues.Received, acknowledgeBy, resolveBy);
            }
            catch (PostgresException clash) when (IsTicketClash(clash) && attempt < TicketAttempts)
            {
                await scope.Transaction.RollbackAsync(TicketSavepoint, ct);
            }
        }
    }

    private static bool IsTicketClash(PostgresException error) =>
        error.ConstraintName == TicketConstraint; // set only on the unique violation of that index

    private object RowOf(Guid id, string ticketNumber, ValidGrievance grievance, GrievanceCaller caller,
        DateTimeOffset now, DateTimeOffset acknowledgeBy, DateTimeOffset resolveBy)
    {
        var description = encryptor.Encrypt(grievance.Description, AssociatedData(id, "description"));
        return new
        {
            id, ticketNumber, grievance.Category, grievance.TargetType, grievance.TargetId,
            descriptionEnc = description.Ciphertext, keyVersion = description.KeyVersion,
            contactEmailEnc = EncryptOrNull(grievance.Email, id, "contact_email"),
            contactPhoneEnc = EncryptOrNull(grievance.PhoneE164, id, "contact_phone"),
            contactEmailHash = grievance.Email is { } email ? guestKeys.ContactKeyOf(ticketNumber, email) : null,
            contactPhoneHash = grievance.PhoneE164 is { } phone ? guestKeys.ContactKeyOf(ticketNumber, phone) : null,
            caller.UserId, caller.DeviceKey, caller.IpKey, status = GrievanceValues.Received, acknowledgeBy,
            resolveBy, now
        };
    }

    private byte[]? EncryptOrNull(string? plaintext, Guid id, string column) =>
        plaintext is null ? null : encryptor.Encrypt(plaintext, AssociatedData(id, column)).Ciphertext;

    /// <summary>Binds a value to its row and column, so a copied ciphertext fails to decrypt.</summary>
    internal static string AssociatedData(Guid id, string column) => $"support.grievances:{id}:{column}";

    private const string InsertSql = """
        INSERT INTO support.grievances (id, ticket_number, category, target_type, target_id, description_enc,
            contact_email_enc, contact_phone_enc, contact_email_hash, contact_phone_hash, key_version, user_id,
            device_key, ip_key, status, acknowledge_by, resolve_by, created_at)
        VALUES (@id, @ticketNumber, @Category, @TargetType, @TargetId, @descriptionEnc, @contactEmailEnc,
            @contactPhoneEnc, @contactEmailHash, @contactPhoneHash, @keyVersion, @UserId, @DeviceKey, @IpKey, @status,
            @acknowledgeBy, @resolveBy, @now)
        """;
}
