using Dapper;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-083 design §9.4: the kinds of place we take from the map against the catalog as it is. A category that is
/// renamed, closed or given another typical place fails here instead of letting a home, or nothing, in.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class StarterKindsCatalogTests(PostgresFixture database) : StarterListingTestBase(database)
{
    private sealed record CatalogCategory(string Slug, string TypicalLocationType, bool IsStay);

    [Fact]
    public async Task Each_kind_names_a_category_that_we_can_list_a_shop_in()
    {
        await using var services = Services();
        var catalog = new StarterCatalog(
            await services.GetRequiredService<ISearchVocabularySource>().GetAsync(CancellationToken.None),
            await services.GetRequiredService<ICategoryRuleSource>().GetAsync(CancellationToken.None));

        var without = StarterKinds.All.Where(kind => catalog.OpenCategoryOf(kind.Value) is null)
            .Select(kind => kind.Key);

        Assert.Empty(without);
    }

    [Fact]
    public async Task A_kind_that_isn_t_marked_as_a_possible_home_is_a_shop_in_the_catalog_and_no_place_to_stay()
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        // A category without a typical place of its own has its parent's, else the platform's.
        var categories = (await connection.QueryAsync<CatalogCategory>("""
            SELECT category.slug::text AS slug,
                   coalesce(own.typical_location_type, parents.typical_location_type,
                     platform.typical_location_type) AS typicalLocationType,
                   EXISTS (SELECT 1 FROM taxonomy.attribute_definitions attribute
                           WHERE attribute.category_id IN (category.id, category.parent_id)
                             AND attribute.key = @marker) AS isStay
            FROM taxonomy.categories category
            LEFT JOIN taxonomy.category_profiles own ON own.category_id = category.id
            LEFT JOIN taxonomy.category_profiles parents ON parents.category_id = category.parent_id
            LEFT JOIN taxonomy.category_profiles platform ON platform.category_id IS NULL
            """, new { marker = StayCategories.MarkerKey })).ToDictionary(category => category.Slug);

        var shops = StarterKinds.All.Where(kind => !kind.Value.MayBeAHome)
            .Select(kind => (kind.Key, Category: categories[kind.Value.CategorySlug])).ToList();

        Assert.True(shops.Count > 40, $"Only {shops.Count} kinds are shops."); // else the two below prove nothing
        Assert.DoesNotContain(shops, shop => shop.Category.TypicalLocationType != "STOREFRONT");
        Assert.DoesNotContain(shops, shop => shop.Category.IsStay);
    }

    [Fact]
    public void Only_the_banks_are_listed_by_us_alone() =>
        Assert.Equal(["amenity=atm", "amenity=bank"],
            StarterKinds.All.Where(kind => kind.Value.IsDirectoryEntry).Select(kind => kind.Key).Order());
}
