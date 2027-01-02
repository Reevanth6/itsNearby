using Dapper;
using ItsNearby.Modules.Taxonomy.Contracts;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// PROV-01.1 by address (ST-119 design §2.4): the listings with a public address like one of a draft's, in the same
/// locality, and a name partly the same. An address alone never matches: two businesses share a building. A
/// service-area branch has no public address (LOC-05), so nobody's home is compared.
/// </summary>
internal static class AddressMatches
{
    /// <summary>With the address, less of the name is enough than alone (provisional; design §2.4).</summary>
    public const double NameSimilarityThreshold = 0.4;

    /// <summary>The most alike by name that are compared: one common name can fill a locality.</summary>
    public const int MostCompared = 200;

    private const string SameLocalitySql = $"""
        SELECT listed.business_id AS businessId, listed.public_address_text AS listedAddress,
               drafted.public_address_text AS draftAddress, listed.locality_id AS localityId
        FROM provider.branches drafted
        JOIN provider.branches listed ON listed.locality_id = drafted.locality_id
        JOIN provider.businesses business ON business.id = listed.business_id
        WHERE drafted.business_id = @draftId AND drafted.status <> 'ARCHIVED'
          AND drafted.public_address_text IS NOT NULL
          AND listed.status = 'PUBLISHED' AND listed.public_address_text IS NOT NULL
          AND business.display_name % @name
          AND {StarterListings.VisibleSql}
        ORDER BY similarity(business.display_name, @name) DESC, listed.id
        LIMIT @limit
        """;

    /// <summary>The businesses' ids; the caller says which of them may be shown.</summary>
    public static async Task<Guid[]> FindAsync(NpgsqlConnection connection, NpgsqlTransaction transaction,
        (Guid DraftId, string Name) draft, SearchVocabulary vocabulary, CancellationToken ct)
    {
        await DuplicateFinder.SetNameThresholdAsync(connection, transaction, NameSimilarityThreshold, ct);
        var pairs = (await connection.QueryAsync<AddressPair>(new CommandDefinition(SameLocalitySql,
            new { draftId = draft.DraftId, name = draft.Name, limit = MostCompared }, transaction,
            cancellationToken: ct))).AsList();
        var namesOf = pairs.Select(pair => pair.LocalityId).Distinct()
            .ToDictionary(localityId => localityId, localityId => NamesOf(localityId, vocabulary));
        return pairs
            .Where(pair => AddressWords.AreAlike(pair.ListedAddress, pair.DraftAddress, namesOf[pair.LocalityId]))
            .Select(pair => pair.BusinessId).Distinct().ToArray();
    }

    private static string[] NamesOf(Guid localityId, SearchVocabulary vocabulary) =>
        vocabulary.Localities.Where(locality => locality.Id == localityId)
            .SelectMany(locality => locality.Aliases.Append(locality.NameEn).Append(locality.NameKn ?? ""))
            .ToArray();

    private sealed record AddressPair(Guid BusinessId, string ListedAddress, string DraftAddress, Guid LocalityId);
}
