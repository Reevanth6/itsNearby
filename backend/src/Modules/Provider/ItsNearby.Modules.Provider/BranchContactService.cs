using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>An API-40.9 PUT: who, which branch, the version they read, and the whole new set.</summary>
public sealed record ContactUpdate(BranchVersionedWrite Write, SetContactsRequest Request);

/// <summary>What <see cref="BranchContactService"/> needs besides its stores (CS-13: four parameters).</summary>
public sealed record BranchContactDependencies(IIdGenerator Ids, BranchContactOptions Options, IAuditLog Audit,
    IAuditActors Actors);

/// <summary>
/// A branch's contacts (ST-051 slice 3: API-40.9; design §15.1, §15.3) and 01 §4.5's phone rule (DEC-048). The
/// permission is checked first on a short read (API-04.2); then the request; then, in one transaction, the business
/// and the branch are locked (CS-45), the permission and version checked again, and the set replaced. On a VERIFIED
/// business a changed set of public numbers takes effect at once, is audited, and is counted under the branch lock,
/// so two racing saves can't both stay under the limit; the change after the limit flags the branch for staff.
/// </summary>
public sealed class BranchContactService(IDbConnectionFactory database, BranchAccess access,
    BranchContactDependencies dependencies)
{
    public async Task<Result<BranchContactsDto>> SetAsync(ContactUpdate update, CancellationToken ct)
    {
        BranchRow? current;
        await using (var reading = await database.OpenAsync(ct))
            current = await access.ReadAllowedAsync(reading, update.Write.Caller, update.Write.BranchId, ct);
        if (current is null) return Result<BranchContactsDto>.Fail(ProviderErrors.BranchNotFound);
        var contacts = BranchContactRules.Check(update.Request);
        if (!contacts.IsSuccess) return Result<BranchContactsDto>.Fail(contacts.Error);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var locked = await access.LockAsync(connection, transaction, update.Write, current.BusinessId, ct);
        if (!locked.IsSuccess) return Result<BranchContactsDto>.Fail(locked.Error);
        var write = new BranchWrite(connection, transaction, update.Write.BranchId, update.Write.Caller);
        var previous = await ReadAsync(connection, transaction, write.BranchId, ct);
        await ReplaceAsync(write, contacts.Value, ct);
        var isFlagged = IsCountedPhoneChange(locked.Value.Business, previous, contacts.Value)
            && await RecordPhoneChangeAsync(write, locked.Value.Business, previous, contacts.Value, ct);
        await TouchAsync(write, isFlagged, ct);
        var saved = await ReadAsync(connection, transaction, write.BranchId, ct);
        var branch = (await BranchRows.ReadAsync(connection, transaction, write.BranchId, ct))!;
        await transaction.CommitAsync(ct);
        return Result<BranchContactsDto>.Ok(new BranchContactsDto(saved, branch.Version));
    }

    /// <summary>The branch's contacts in the order they were sent (ids are time-ordered, UUIDv7).</summary>
    public static async Task<IReadOnlyList<BranchContactDto>> ReadAsync(NpgsqlConnection connection,
        NpgsqlTransaction? transaction, Guid branchId, CancellationToken ct) =>
        (await connection.QueryAsync<BranchContactDto>(new CommandDefinition("""
            SELECT kind, value, is_primary AS isPrimary FROM provider.branch_contacts
            WHERE branch_id = @branchId ORDER BY id
            """, new { branchId }, transaction, cancellationToken: ct))).ToList();

    /// <summary>
    /// DEC-048: only a verified business's change counts, and only one that replaces numbers it had; a branch's first
    /// numbers, an email change, or the same numbers in another order are not a change.
    /// </summary>
    private static bool IsCountedPhoneChange(ScopedBusiness business, IReadOnlyList<BranchContactDto> previous,
        IReadOnlyList<BranchContactDto> next)
    {
        var previousPhones = BranchContactRules.PhoneNumbersOf(previous);
        return business.VerificationStatus == VerificationStatuses.Verified && previousPhones.Count > 0
            && !previousPhones.SetEquals(BranchContactRules.PhoneNumbersOf(next));
    }

    private async Task ReplaceAsync(BranchWrite write, IReadOnlyList<BranchContactDto> contacts, CancellationToken ct)
    {
        await write.Connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM provider.branch_contacts WHERE branch_id = @branchId", new { branchId = write.BranchId },
            write.Transaction, cancellationToken: ct));
        foreach (var contact in contacts)
            await write.Connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO provider.branch_contacts (id, branch_id, kind, value, is_primary, is_public, source)
                VALUES (@id, @branchId, @Kind, @Value, @IsPrimary, true, 'PROVIDER')
                """, new
            {
                id = dependencies.Ids.NewId(),
                branchId = write.BranchId,
                contact.Kind,
                contact.Value,
                contact.IsPrimary
            }, write.Transaction, cancellationToken: ct));
    }

    /// <summary>
    /// 01 §4.5: the change is kept (append-only), counted and audited, with counts and the reason only, never a
    /// number (OPS-01.1). True when it passed the limit: the branch then waits for staff, its numbers still public
    /// ("effective immediately").
    /// </summary>
    private async Task<bool> RecordPhoneChangeAsync(BranchWrite write, ScopedBusiness business,
        IReadOnlyList<BranchContactDto> previous, IReadOnlyList<BranchContactDto> next, CancellationToken ct)
    {
        var options = dependencies.Options;
        var changesInWindow = await write.Connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            INSERT INTO provider.branch_contact_changes (id, branch_id, previous_phones, actor_user_id)
            VALUES (@id, @branchId, @previousPhones, @caller);
            SELECT count(*)::int FROM provider.branch_contact_changes
            WHERE branch_id = @branchId AND occurred_at > now() - make_interval(days => @windowDays);
            """, new
        {
            id = dependencies.Ids.NewId(),
            branchId = write.BranchId,
            previousPhones = BranchContactRules.PhoneNumbersOf(previous).Order(StringComparer.Ordinal).ToArray(),
            caller = write.Caller,
            windowDays = options.ChangeWindowDays
        }, write.Transaction, cancellationToken: ct));
        var isOverLimit = changesInWindow > options.PhoneChangesPer30Days;
        await AuditAsync(write, business.Id, new
        {
            from = BranchContactRules.PhoneNumbersOf(previous).Count,
            to = BranchContactRules.PhoneNumbersOf(next).Count,
            count = changesInWindow,
            reasonCode = isOverLimit ? ContactReviewReasons.PhoneChangeLimit : null
        }, ct);
        return isOverLimit;
    }

    /// <summary>
    /// One UPDATE of the branch, so its version moves once (API-01.3): the touch, and the staff flag when this change
    /// passed the limit. A flag already set stays until staff clear it.
    /// </summary>
    private static Task TouchAsync(BranchWrite write, bool isFlagged, CancellationToken ct) =>
        write.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.branches
            SET updated_at = now(), contact_review_reason = coalesce(@reason, contact_review_reason)
            WHERE id = @branchId
            """, new { reason = isFlagged ? ContactReviewReasons.PhoneChangeLimit : null, branchId = write.BranchId },
            write.Transaction, cancellationToken: ct));

    private Task AuditAsync(BranchWrite write, Guid businessId, object diff, CancellationToken ct) =>
        dependencies.Audit.WriteAsync(write.Connection, write.Transaction, new AuditEntry(
            AuditActions.BranchPhonesChanged, AuditCategories.Ownership, AuditTargets.Branch, write.BranchId,
            dependencies.Actors.CurrentUser(write.Caller), dependencies.Actors.CurrentCorrelationId())
        {
            BusinessId = businessId, BranchId = write.BranchId, Diff = diff
        }, ct);
}

/// <summary><c>branches.contact_review_reason</c> values (migration 0052, DEC-048).</summary>
public static class ContactReviewReasons
{
    public const string PhoneChangeLimit = "PHONE_CHANGE_LIMIT";
}
