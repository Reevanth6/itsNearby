using Dapper;
using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Taxonomy;

/// <summary>Where a taxonomy snapshot comes from (the database; a fake in unit tests).</summary>
public interface ITaxonomySource
{
    Task<TaxonomySnapshot> LoadAsync(CancellationToken ct);
}

/// <summary>
/// Loads the whole taxonomy in one round trip (03 §3.3; a few hundred categories, DEC-010), with the locality
/// gazetteer (about 1,600 localities, ST-024), the active search synonyms (ST-031) and the freshness windows
/// (ST-032).
/// </summary>
public sealed class TaxonomyStore(IDbConnectionFactory database, TaxonomyOptions options) : ITaxonomySource
{
    // Categories without an English name are left out: every category has one (03 §3.3 translations, 08 §1.4).
    private const string LoadSql = """
        SELECT c.id, c.parent_id AS parentId, c.slug::text AS slug, c.kind, c.cluster, c.sort_order AS sortOrder,
               c.icon_key AS iconKey, c.is_active AS isActive, en.name AS nameEn, kn.name AS nameKn,
               en.description AS descriptionEn, kn.description AS descriptionKn
        FROM taxonomy.categories c
        JOIN taxonomy.category_translations en ON en.category_id = c.id AND en.locale = 'en'
        LEFT JOIN taxonomy.category_translations kn ON kn.category_id = c.id AND kn.locale = 'kn';

        SELECT category_id AS categoryId, alias, locale FROM taxonomy.category_aliases;

        SELECT code, name_en AS nameEn, name_kn AS nameKn, sort_order AS sortOrder, is_active AS isActive,
               is_restricted AS isRestricted, home_shortcut_rank::int AS homeShortcutRank
        FROM taxonomy.clusters;

        SELECT category_id AS categoryId, typical_location_type AS typicalLocationType,
               allowed_location_types AS allowedLocationTypes, allowed_price_types AS allowedPriceTypes,
               required_credential AS requiredCredential, is_stock_tracked AS isStockTracked,
               is_restricted AS isRestricted, is_directory_only AS isDirectoryOnly,
               are_reviews_enabled AS areReviewsEnabled, review_dimensions AS reviewDimensions,
               are_promotions_allowed AS arePromotionsAllowed,
               are_batches_allowed AS areBatchesAllowed,
               is_closed_to_businesses AS isClosedToBusinesses
        FROM taxonomy.category_profiles;

        SELECT category_id AS categoryId, key, data_type AS dataType, unit, enum_values AS enumValues,
               enum_labels_en AS enumLabelsEn, enum_labels_kn AS enumLabelsKn, is_required AS isRequired,
               is_identity AS isIdentity, label_en AS labelEn, label_kn AS labelKn
        FROM taxonomy.attribute_definitions;

        SELECT id, name_en AS nameEn, name_kn AS nameKn, slug::text AS slug, aliases, ST_Y(centroid::geometry) AS lat,
               ST_X(centroid::geometry) AS lon, area_id AS areaId, kind,
               is_priority_neighborhood AS isPriorityNeighborhood
        FROM taxonomy.localities;

        SELECT locale, term_normalized AS termNormalized, expands_to AS expandsTo, kind
        FROM taxonomy.search_synonyms WHERE is_active;

        SELECT category_id AS categoryId, field, fresh_for AS freshFor FROM taxonomy.freshness_policies;

        SELECT category_id AS categoryId, locale, term_normalized AS termNormalized, is_home AS isHome
        FROM taxonomy.category_rented_items WHERE is_active ORDER BY id;
        """;

    public async Task<TaxonomySnapshot> LoadAsync(CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var results = await connection.QueryMultipleAsync(
            new CommandDefinition(LoadSql, cancellationToken: ct));
        var rows = new TaxonomyRows(
            (await results.ReadAsync<CategoryRow>()).ToList(),
            (await results.ReadAsync<AliasRow>()).ToList(),
            (await results.ReadAsync<ClusterRow>()).ToList(),
            (await results.ReadAsync<ProfileRow>()).ToList(),
            (await results.ReadAsync<AttributeRow>()).ToList(),
            (await results.ReadAsync<LocalityRow>()).ToList(),
            (await results.ReadAsync<SynonymRow>()).ToList(),
            (await results.ReadAsync<FreshnessRow>()).ToList())
        {
            RentedItems = (await results.ReadAsync<RentedItemRow>()).ToList()
        };
        return TaxonomySnapshot.Build(rows, options.MisspellingThreshold);
    }
}
