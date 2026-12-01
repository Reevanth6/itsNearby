using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// API-10.9 consents (ID-02.0, ID-05, LEG-02, LEG-04, 05 §4 rights handling). identity.consents is append-only:
/// every decision is a new row with its policy version and channel, and the latest row per type is the current
/// decision. Required consents count only when granted for the current policy version.
/// </summary>
public sealed class ConsentService(IDbConnectionFactory database, IIdGenerator ids, IClock clock,
    PrivacyOptions privacy)
{
    public async Task<Outcome<ConsentsDto>> GetAsync(SignedInSession caller, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new DbScope(connection, transaction);
        if (await UserAccounts.LiveSessionAsync(scope, caller, ct) is null)
            return Outcome<ConsentsDto>.Fail(IdentityErrors.SessionInvalid);
        return Outcome<ConsentsDto>.Ok(await ReadAsync(scope, caller.UserId, ct));
    }

    /// <summary>Records each decision; the channel (WEB, ANDROID, IOS) is the session's client type.</summary>
    public async Task<Outcome<ConsentsDto>> RecordAsync(SignedInSession caller, RecordConsentsRequest request,
        CancellationToken ct)
    {
        var validation = Validate(request);
        if (!validation.IsSuccess) return validation.As<ConsentsDto>();

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var scope = new DbScope(connection, transaction);
        var session = await UserAccounts.LiveSessionAsync(scope, caller, ct);
        if (session is null) return Outcome<ConsentsDto>.Fail(IdentityErrors.SessionInvalid);

        var now = clock.UtcNow;
        var rows = validation.Value.Select(consent => new
        {
            id = ids.NewId(), userId = caller.UserId, type = consent.Type, granted = consent.Granted,
            policyVersion = consent.PolicyVersion, source = session.ClientType, now
        });
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO identity.consents (id, user_id, consent_type, granted, policy_version, source, created_at)
            VALUES (@id, @userId, @type, @granted, @policyVersion, @source, @now)
            """, rows, transaction, cancellationToken: ct));
        var consents = await ReadAsync(scope, caller.UserId, ct);
        await transaction.CommitAsync(ct);
        return Outcome<ConsentsDto>.Ok(consents);
    }

    /// <summary>
    /// DEC-006 consent gate: true when TERMS, PRIVACY and AGE_18_PLUS are each granted for their current version.
    /// </summary>
    public async Task<bool> HasRequiredAsync(Guid userId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var consents = await LatestAsync(connection, transaction: null, userId, ct);
        return MissingOf(consents).Count == 0;
    }

    private async Task<ConsentsDto> ReadAsync(DbScope scope, Guid userId, CancellationToken ct)
    {
        var consents = await LatestAsync(scope.Connection, scope.Transaction, userId, ct);
        var currentVersions = ConsentTypes.All.ToDictionary(type => type, privacy.CurrentVersionOf);
        return new ConsentsDto(consents, MissingOf(consents), currentVersions);
    }

    /// <summary>
    /// The latest decision per type; uuid v7 ids break a tie between rows written at the same instant.
    /// </summary>
    private async Task<List<ConsentDto>> LatestAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        Guid userId, CancellationToken ct)
    {
        var latest = await connection.QueryAsync<LatestConsent>(new CommandDefinition("""
            SELECT DISTINCT ON (consent_type) consent_type AS type, granted, policy_version AS policyVersion,
                   created_at AS recordedAtUtc
            FROM identity.consents WHERE user_id = @userId
            ORDER BY consent_type, created_at DESC, id DESC
            """, new { userId }, transaction, cancellationToken: ct));
        return latest.Select(consent => new ConsentDto(consent.Type, consent.Granted, consent.PolicyVersion,
            consent.RecordedAt, consent.PolicyVersion == privacy.CurrentVersionOf(consent.Type))).ToList();
    }

    /// <summary>Required consents (ID-02.0) not granted for the current version.</summary>
    private static List<string> MissingOf(List<ConsentDto> consents) =>
        ConsentTypes.Required
            .Where(type => !consents.Any(consent =>
                consent.Type == type && consent.Granted && consent.IsCurrentVersion))
            .ToList();

    /// <summary>
    /// One entry per known type, each with granted and the current version of its policy: a decision about an
    /// old or unknown text is not consent (LEG-04).
    /// </summary>
    private Outcome<IReadOnlyList<ValidConsent>> Validate(RecordConsentsRequest request)
    {
        if (request.Consents is not { Count: > 0 } consents)
            return Fail("consents must list at least one decision.");
        var valid = new List<ValidConsent>();
        foreach (var consent in consents)
        {
            if (consent?.Type is not { } type || !ConsentTypes.All.Contains(type))
                return Fail($"type must be one of {string.Join(", ", ConsentTypes.All)}.");
            if (consent.Granted is not { } granted) return Fail($"granted is required for {type}.");
            if (consent.PolicyVersion != privacy.CurrentVersionOf(type))
                return Fail($"policyVersion for {type} must be the current version, {privacy.CurrentVersionOf(type)}.");
            if (valid.Any(earlier => earlier.Type == type)) return Fail($"{type} is listed more than once.");
            valid.Add(new ValidConsent(type, granted, consent.PolicyVersion));
        }
        return Outcome<IReadOnlyList<ValidConsent>>.Ok(valid);
    }

    private static Outcome<IReadOnlyList<ValidConsent>> Fail(string message) =>
        Outcome<IReadOnlyList<ValidConsent>>.Fail(IdentityErrors.Validation(message));

    private sealed record ValidConsent(string Type, bool Granted, string PolicyVersion);

    // Npgsql reads timestamptz as UTC DateTime; Dapper's constructor mapping needs the exact type.
    private sealed record LatestConsent(string Type, bool Granted, string PolicyVersion, DateTime RecordedAtUtc)
    {
        public DateTimeOffset RecordedAt => new(RecordedAtUtc, TimeSpan.Zero);
    }
}
