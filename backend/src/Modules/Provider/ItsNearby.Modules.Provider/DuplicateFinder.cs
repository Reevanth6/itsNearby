using Dapper;
using ItsNearby.Modules.Taxonomy.Contracts;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>API-40.2 request. <c>CategoryId</c> is accepted as 03 has it, and not used to match yet.</summary>
public sealed record DuplicateCheckRequest(string? Name, string? Phone, double? Lat, double? Lon, Guid? CategoryId);

/// <summary>
/// A business that may be the one being created (PROV-01.1). Name, area, a coarse score and whether it can be
/// claimed: never a phone, an address, a point or which signal matched (security review ST-050 S-3).
/// </summary>
public sealed record DuplicateCandidate(Guid BusinessId, string Name, string? LocalityName, string MatchScore,
    bool Claimable);

/// <summary>
/// Finds possible duplicates (PROV-01.1): a published business whose branch has the same public phone, or whose name
/// is at least 0.6 similar (trigram) and, when a point is given, has a published branch within 200 m. The caller's
/// own drafts count too; other people's drafts never show. For staff who look at a draft
/// (<see cref="LinkCandidates"/>), also by the phones its own page shows and by its address
/// (<see cref="AddressMatches"/>).
/// </summary>
public static class DuplicateFinder
{
    public const int MaximumCandidates = 5;
    public const double NameSimilarityThreshold = 0.6;
    public const double HighNameSimilarity = 0.8;
    public const int NearbyMetres = 200;

    private const string CandidatesSql = $"""
        WITH phones AS (
          SELECT @phone::text AS value
          UNION
          SELECT contact.value
          FROM provider.branch_contacts contact
          JOIN provider.branches branch ON branch.id = contact.branch_id
          WHERE branch.business_id = @draftId::uuid AND branch.status <> 'ARCHIVED'
            AND contact.kind IN ('PHONE','WHATSAPP') AND contact.is_public),
        phone_matches AS (
          SELECT DISTINCT branch.business_id
          FROM phones
          JOIN provider.branch_contacts contact ON contact.value = phones.value
          JOIN provider.branches branch ON branch.id = contact.branch_id
          WHERE contact.kind IN ('PHONE','WHATSAPP') AND contact.is_public AND branch.status = 'PUBLISHED'),
        name_matches AS (
          SELECT business.id AS business_id
          FROM provider.businesses business
          WHERE business.display_name % @name
            AND (@lat::double precision IS NULL OR EXISTS (
              SELECT 1 FROM provider.branches branch
              WHERE branch.business_id = business.id AND branch.status = 'PUBLISHED'
                AND ST_DWithin(branch.public_point,
                               ST_SetSRID(ST_MakePoint(@lon, @lat), 4326)::geography, @nearbyMetres))))
        SELECT business.id AS businessId, business.display_name AS name,
               business.verification_status AS verificationStatus,
               business.id IN (SELECT business_id FROM phone_matches) AS isPhoneMatch,
               business.id = ANY(@atSameAddress) AS isAddressMatch,
               similarity(business.display_name, @name)::double precision AS nameSimilarity,
               (SELECT branch.locality_id FROM provider.branches branch
                WHERE branch.business_id = business.id AND branch.status = 'PUBLISHED'
                ORDER BY branch.published_at, branch.id LIMIT 1) AS localityId
        FROM provider.businesses business
        WHERE business.id IN (SELECT business_id FROM phone_matches UNION SELECT business_id FROM name_matches
                              UNION SELECT unnest(@atSameAddress))
          AND business.archived_at IS NULL
          AND ((business.publication_status = 'PUBLISHED' AND business.operational_status <> 'SUSPENDED')
               OR (business.created_by = @caller AND business.publication_status = 'DRAFT'))
          AND {StarterListings.VisibleSql}
        ORDER BY isPhoneMatch DESC, isAddressMatch DESC, nameSimilarity DESC, business.id
        LIMIT @limit
        """;

    /// <summary>Up to <see cref="MaximumCandidates"/> candidates, the strongest first.</summary>
    public static async Task<IReadOnlyList<DuplicateCandidate>> FindAsync(NpgsqlConnection connection,
        DuplicateQuery query, SearchVocabulary vocabulary, CancellationToken ct)
    {
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var candidates = await FindInAsync(connection, transaction, query, vocabulary, ct);
        await transaction.CommitAsync(ct);
        return candidates;
    }

    /// <summary>
    /// The same, inside the caller's transaction: a link (API-90.4b) checks its target under its locks (design §29).
    /// </summary>
    public static async Task<IReadOnlyList<DuplicateCandidate>> FindInAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, DuplicateQuery query, SearchVocabulary vocabulary, CancellationToken ct)
    {
        var atSameAddress = query.DraftId is { } draftId
            ? await AddressMatches.FindAsync(connection, transaction, (draftId, query.Name), vocabulary, ct)
            : [];
        await SetNameThresholdAsync(connection, transaction, NameSimilarityThreshold, ct);
        var rows = await connection.QueryAsync<CandidateRow>(new CommandDefinition(CandidatesSql, new
        {
            query.Name, query.Phone, query.Lat, query.Lon, query.DraftId, atSameAddress, caller = query.CallerUserId,
            nearbyMetres = NearbyMetres, limit = MaximumCandidates
        }, transaction, cancellationToken: ct));

        var localities = vocabulary.Localities.ToDictionary(locality => locality.Id, locality => locality.NameEn);
        return rows.Select(row => new DuplicateCandidate(row.BusinessId, row.Name,
            row.LocalityId is { } id ? localities.GetValueOrDefault(id) : null,
            row.IsPhoneMatch || row.IsAddressMatch || row.NameSimilarity >= HighNameSimilarity ? "HIGH" : "MEDIUM",
            row.VerificationStatus != BusinessStatuses.Verified)).ToList();
    }

    /// <summary>
    /// How alike the % operator, which uses ix_business_name_trgm, asks two names to be, for this transaction only.
    /// </summary>
    internal static Task SetNameThresholdAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        double threshold, CancellationToken ct) => connection.ExecuteAsync(new CommandDefinition(
        "SELECT set_config('pg_trgm.similarity_threshold', @threshold, true)",
        new { threshold = threshold.ToString(System.Globalization.CultureInfo.InvariantCulture) }, transaction,
        cancellationToken: ct));

    private sealed record CandidateRow(Guid BusinessId, string Name, string VerificationStatus, bool IsPhoneMatch,
        bool IsAddressMatch, double NameSimilarity, Guid? LocalityId);
}

/// <summary>What the duplicate check compares: the name, the phone in E.164 if any, a point if any.</summary>
public sealed record DuplicateQuery(Guid CallerUserId, string Name, string? Phone, double? Lat, double? Lon)
{
    /// <summary>
    /// A draft whose own public phones and addresses are compared too. For staff only: the answer to the person who
    /// owns the draft would tell them which address is listed (security review ST-050 S-3).
    /// </summary>
    public Guid? DraftId { get; init; }
}

/// <summary>Business status values (03 §3.2, SM-03) used in code.</summary>
public static class BusinessStatuses
{
    public const string Verified = "VERIFIED";
    public const string Unverified = "UNVERIFIED";
    public const string Draft = "DRAFT";
    public const string Published = "PUBLISHED";
    public const string NeverManaged = "NEVER_MANAGED";
    public const string Unmanaged = "UNMANAGED";
}
