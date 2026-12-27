using System.Security.Cryptography;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Support;

/// <summary>Who is asking for a ticket's status: a signed-in user, if any, and the caller's IP key.</summary>
internal sealed record LookupCaller(Guid? UserId, byte[]? IpKey);

/// <summary>
/// A ticket's status for its complainant (ST-080 design §10, security S-2, S-4). A signed-in caller who raised the
/// ticket needs only its number; everyone else needs the number and a contact given on it. Every miss gives the same
/// 404 (<see cref="SupportErrors.TicketNotFound"/>) after the same hash work, so neither the body nor the time tells
/// an unknown ticket from a wrong contact. Misses are recorded and limited an hour per ticket, per IP and per contact;
/// over a limit the answer is the same 404, even for the right contact (never for the signed-in person who raised it).
/// </summary>
internal sealed class GrievanceLookup(
    IDbConnectionFactory database, IIdGenerator ids, IClock clock, GrievanceOptions options, GuestKeys guestKeys)
{
    private const int MaxStoredTicketLength = 16;
    private const string ContactPurpose = "lookup";

    public async Task<SupportOutcome<GrievanceStatus>> StatusAsync(GrievanceStatusRequest request,
        LookupCaller caller, CancellationToken ct)
    {
        var ticketNumber = TicketNumbers.Normalise(request.TicketNumber);
        var typedTicket = Truncate(request.TicketNumber?.Trim().ToUpperInvariant() ?? "");
        var contact = NormaliseContact(request.Contact);
        // Computed on every path: a hit and a miss do the same work (S-2).
        var contactKey = guestKeys.ContactKeyOf(ticketNumber ?? typedTicket, contact);
        var failureKey = guestKeys.ContactKeyOf(ContactPurpose, contact);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new SupportScope(connection, transaction);
        var now = clock.UtcNow;
        await LockAsync(scope, typedTicket, caller.IpKey, failureKey, ct);
        var isBlocked = await IsBlockedAsync(scope, typedTicket, caller.IpKey, failureKey, now, ct);
        var ticket = ticketNumber is null ? null : await FindAsync(scope, ticketNumber, ct);
        // The signed-in person who raised the ticket is no guess, so guesses made at their ticket by others can't
        // shut them out of its status (security scan 2026-12-26); the limits still hold for a contact.
        if (ticket is not null && Matches(ticket, caller.UserId, contactKey) is var (isContact, isOwner)
                               && (isOwner || (isContact && !isBlocked)))
        {
            await transaction.CommitAsync(ct);
            return SupportOutcome<GrievanceStatus>.Ok(ticket.ToStatus());
        }
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO support.grievance_lookup_failures (id, ticket_number, ip_key, contact_hash, failed_at)
            VALUES (@id, @typedTicket, @ipKey, @failureKey, @now)
            """, new { id = ids.NewId(), typedTicket, ipKey = caller.IpKey, failureKey, now }, transaction,
            cancellationToken: ct));
        await transaction.CommitAsync(ct);
        return SupportOutcome<GrievanceStatus>.Fail(SupportErrors.TicketNotFound);
    }

    /// <summary>An email lower-cased, a phone in E.164; anything else as typed, trimmed and lower-cased.</summary>
    internal static string NormaliseContact(string? typed)
    {
        var trimmed = typed?.Trim() ?? "";
        if (trimmed.Contains('@')) return GrievanceValidation.NormaliseEmail(trimmed) ?? trimmed.ToLowerInvariant();
        return GrievanceValidation.NormalisePhone(trimmed) ?? trimmed.ToLowerInvariant();
    }

    private static (bool IsContact, bool IsOwner) Matches(TicketRow ticket, Guid? userId, byte[] contactKey)
    {
        var isEmail = ticket.ContactEmailHash is { } emailHash && CryptographicOperations.FixedTimeEquals(emailHash,
            contactKey);
        var isPhone = ticket.ContactPhoneHash is { } phoneHash && CryptographicOperations.FixedTimeEquals(phoneHash,
            contactKey);
        var isOwner = userId is not null && ticket.UserId.Equals(userId);
        return (isEmail | isPhone, isOwner);
    }

    /// <summary>
    /// The ticket's, the IP's and the contact's locks, in that order (CS-45), so guesses sent at once take turns and
    /// each counts the misses before it: a burst can't get past the failure limits (CS-46).
    /// </summary>
    private static async Task LockAsync(SupportScope scope, string typedTicket, byte[]? ipKey, byte[] failureKey,
        CancellationToken ct)
    {
        var lockKeys = new[]
        {
            $"support.lookup:ticket:{typedTicket}",
            ipKey is null ? null : $"support.lookup:ip:{Convert.ToHexString(ipKey)}",
            $"support.lookup:contact:{Convert.ToHexString(failureKey)}"
        };
        foreach (var lockKey in lockKeys.OfType<string>())
            await scope.Connection.ExecuteAsync(new CommandDefinition(
                "SELECT pg_advisory_xact_lock(hashtextextended(@lockKey, 0))", new { lockKey }, scope.Transaction,
                cancellationToken: ct));
    }

    private async Task<bool> IsBlockedAsync(SupportScope scope, string typedTicket, byte[]? ipKey, byte[] failureKey,
        DateTimeOffset now, CancellationToken ct)
    {
        var failures = await scope.Connection.QuerySingleAsync<FailureCounts>(new CommandDefinition("""
            SELECT
              count(*) FILTER (WHERE ticket_number = @typedTicket) AS ByTicket,
              count(*) FILTER (WHERE ip_key = @ipKey) AS ByIp,
              count(*) FILTER (WHERE contact_hash = @failureKey) AS ByContact
            FROM support.grievance_lookup_failures
            WHERE failed_at > @since
              AND (ticket_number = @typedTicket OR ip_key = @ipKey OR contact_hash = @failureKey)
            """, new { typedTicket, ipKey, failureKey, since = now.AddHours(-1) }, scope.Transaction,
            cancellationToken: ct));
        return failures.ByTicket >= options.LookupFailuresPerTicketPerHour
            || failures.ByIp >= options.LookupFailuresPerIpPerHour
            || failures.ByContact >= options.LookupFailuresPerContactPerHour;
    }

    private static Task<TicketRow?> FindAsync(SupportScope scope, string ticketNumber, CancellationToken ct) =>
        scope.Connection.QuerySingleOrDefaultAsync<TicketRow>(new CommandDefinition("""
            SELECT ticket_number AS TicketNumber, status, category, acknowledge_by AS AcknowledgeBy,
                   resolve_by AS ResolveBy, reason_code AS ReasonCode, user_id AS UserId,
                   contact_email_hash AS ContactEmailHash, contact_phone_hash AS ContactPhoneHash
            FROM support.grievances WHERE ticket_number = @ticketNumber
            """, new { ticketNumber }, scope.Transaction, cancellationToken: ct));

    private static string Truncate(string typed) =>
        typed.Length <= MaxStoredTicketLength ? typed : typed[..MaxStoredTicketLength];

    private sealed record FailureCounts(long ByTicket, long ByIp, long ByContact);

    private sealed record TicketRow(
        string TicketNumber, string Status, string Category, DateTime AcknowledgeBy, DateTime ResolveBy,
        string? ReasonCode, Guid? UserId, byte[]? ContactEmailHash, byte[]? ContactPhoneHash)
    {
        // Npgsql reads timestamptz as a UTC DateTime.
        public GrievanceStatus ToStatus() => new(TicketNumber, Status, Category,
            new DateTimeOffset(AcknowledgeBy, TimeSpan.Zero), new DateTimeOffset(ResolveBy, TimeSpan.Zero), ReasonCode);
    }
}
