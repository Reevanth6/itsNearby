using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>An API-40.9 PUT: who, which branch, the version they read, and the whole new set.</summary>
public sealed record ContactUpdate(BranchVersionedWrite Write, SetContactsRequest Request);

/// <summary>What <see cref="BranchContactService"/> needs besides its stores (CS-13: four parameters).</summary>
public sealed record BranchContactDependencies(IIdGenerator Ids, BranchContactOptions Options,
    BranchRecorders Recorders);

/// <summary>
/// A branch's contacts (ST-051 slice 3: API-40.9; design §15.1, §15.3) and 01 §4.5's phone rule (DEC-050). The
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
            current = await access.ReadAllowedAsync(reading, update.Write.Caller, update.Write.BranchId,
                ProviderPermissions.BranchProfileEdit, ct);
        if (current is null) return Result<BranchContactsDto>.Fail(ProviderErrors.BranchNotFound);
        var contacts = BranchContactRules.Check(update.Request);
        if (!contacts.IsSuccess) return Result<BranchContactsDto>.Fail(contacts.Error);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var locked = await access.LockAsync(connection, transaction,
            BranchLockRequest.Shared(update.Write, current.BusinessId, ProviderPermissions.BranchProfileEdit), ct);
        if (!locked.IsSuccess) return Result<BranchContactsDto>.Fail(locked.Error);
        var write = new BranchWrite(connection, transaction, update.Write.BranchId, update.Write.Caller);
        var previous = await ReadAsync(connection, transaction, write.BranchId, ct);
        await ReplaceAsync(write, contacts.Value, ct);
        var isFlagged = IsCountedPhoneChange(locked.Value.Business, previous, contacts.Value)
            && await RecordPhoneChangeAsync(write, locked.Value.Business, previous, contacts.Value, ct);
        var version = await BranchRows.TouchAsync(write, isFlagged ? ContactReviewReasons.PhoneChangeLimit : null, ct);
        var saved = await ReadAsync(connection, transaction, write.BranchId, ct);
        // EVT-09: Search hears of a published branch's contacts only when they changed (both reads share one order).
        if (locked.Value.Branch.IsPublished && !previous.SequenceEqual(saved))
            await dependencies.Recorders.Events.WriteUpdatedAsync(write, new BranchChange(locked.Value.Business.Id,
                [BranchChangedFields.Contacts], locked.Value.Branch.Status, version), ct);
        await transaction.CommitAsync(ct);
        return Result<BranchContactsDto>.Ok(new BranchContactsDto(saved, version));
    }

    /// <summary>
    /// The branch's contacts in a fixed order: phones, WhatsApp, email; the primary first within a kind, then by
    /// value. Not the order sent: one save's rows share <c>created_at</c> and UUIDv7 ids are ordered only to the ms.
    /// </summary>
    public static async Task<IReadOnlyList<BranchContactDto>> ReadAsync(NpgsqlConnection connection,
        NpgsqlTransaction? transaction, Guid branchId, CancellationToken ct) =>
        (await connection.QueryAsync<BranchContactDto>(new CommandDefinition("""
            SELECT kind, value, is_primary AS isPrimary, is_public AS isPublic FROM provider.branch_contacts
            WHERE branch_id = @branchId
            ORDER BY array_position(ARRAY['PHONE', 'WHATSAPP', 'EMAIL'], kind), is_primary DESC, value
            """, new { branchId }, transaction, cancellationToken: ct))).ToList();

    /// <summary>
    /// DEC-050: only a verified business's change counts, and only one that replaces numbers it had; a branch's first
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
                VALUES (@id, @branchId, @Kind, @Value, @IsPrimary, @IsPublic, 'PROVIDER')
                """, new
            {
                id = dependencies.Ids.NewId(),
                branchId = write.BranchId,
                contact.Kind,
                contact.Value,
                contact.IsPrimary,
                contact.IsPublic
            }, write.Transaction, cancellationToken: ct));
    }

    /// <summary>
    /// 01 §4.5: the change is kept (append-only), counted, audited and announced (<c>BranchPhonesChanged</c>), with
    /// counts and the reason only, never a number (OPS-01.1). True when it passed the limit: the branch then waits
    /// for staff, its numbers still public ("effective immediately").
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
        var (phonesBefore, phonesAfter) =
            (BranchContactRules.PhoneNumbersOf(previous).Count, BranchContactRules.PhoneNumbersOf(next).Count);
        await AuditAsync(write, business.Id, new
        {
            from = phonesBefore,
            to = phonesAfter,
            count = changesInWindow,
            reasonCode = isOverLimit ? ContactReviewReasons.PhoneChangeLimit : null
        }, ct);
        // DEC-053 item 5: the business's owners hear of every phone change, so a one-time takeover is noticed (S-15).
        await dependencies.Recorders.Events.WriteAsync(write, ProviderEvents.BranchPhonesChanged,
            new BranchPhonesChangedPayload(write.BranchId, business.Id, phonesBefore, phonesAfter, isOverLimit), ct);
        return isOverLimit;
    }

    private Task AuditAsync(BranchWrite write, Guid businessId, object diff, CancellationToken ct)
    {
        var actors = dependencies.Recorders.Actors;
        return dependencies.Recorders.Audit.WriteAsync(write.Connection, write.Transaction, new AuditEntry(
            AuditActions.BranchPhonesChanged, AuditCategories.Ownership, AuditTargets.Branch, write.BranchId,
            actors.CurrentUser(write.Caller), actors.CurrentCorrelationId())
        {
            BusinessId = businessId, BranchId = write.BranchId, Diff = diff
        }, ct);
    }
}

/// <summary><c>branches.contact_review_reason</c> values (migration 0052, DEC-050).</summary>
public static class ContactReviewReasons
{
    public const string PhoneChangeLimit = "PHONE_CHANGE_LIMIT";
}
