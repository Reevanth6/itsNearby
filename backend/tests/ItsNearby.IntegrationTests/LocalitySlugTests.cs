using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-042 (architect review §11 q1, DEC-035): migration 0037 gives every locality a URL slug for
/// <c>/{locale}/c/{category}/{locality}</c>, and a new locality gets one when it is inserted; 0038 makes the category
/// slug check refuse capitals too.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class LocalitySlugTests(PostgresFixture database)
{
    [Fact]
    public async Task Every_locality_has_a_unique_url_slug()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var (localities, distinctSlugs, malformed) = await connection.QuerySingleAsync<(long, long, long)>("""
            SELECT count(*), count(DISTINCT slug),
                   count(*) FILTER (WHERE slug::text !~ '^[a-z0-9]+(-[a-z0-9]+)*$')
            FROM taxonomy.localities
            """);

        Assert.Equal((localities, 0L), (distinctSlugs, malformed));
    }

    [Theory]
    [InlineData("0193a000-0000-7000-8001-0000000003c5", "beguru")]    // the suburb keeps the plain name
    [InlineData("0193a000-0000-7000-8001-0000000002db", "beguru-2")]  // the village, though its id is lower
    [InlineData("0193a000-0000-7000-8001-00000000056e", "aecs-layout")]
    [InlineData("0193a000-0000-7000-8001-000000000290", "aecs-layout-2")]
    public async Task Of_two_places_with_one_name_the_broader_keeps_the_plain_slug(string localityId, string slug)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var actual = await connection.QuerySingleAsync<string>(
            "SELECT slug::text FROM taxonomy.localities WHERE id = @localityId::uuid", new { localityId });

        Assert.Equal(slug, actual);
    }

    [Theory]
    [InlineData("Beguru", "beguru-3")]           // the next free number after the backfill's
    [InlineData("Ōld Town  Extension (East)", "old-town-extension-east")]  // accents and punctuation dropped
    [InlineData("ಹೊಸ ಬಡಾವಣೆ", "locality")]       // no Latin letters to make a slug from
    public async Task An_inserted_locality_without_a_slug_gets_the_next_free_one(string nameEn, string slug)
    {
        // Rolled back, so the shared database keeps its localities.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var actual = await connection.QuerySingleAsync<string>("""
            INSERT INTO taxonomy.localities (id, name_en, centroid)
            VALUES (gen_random_uuid(), @nameEn, ST_GeogFromText('POINT(77.6 12.97)'))
            RETURNING slug::text
            """, new { nameEn }, transaction);

        Assert.Equal(slug, actual);
    }

    [Theory]
    [InlineData("Beguru-X")]   // citext would let a case-blind check pass this
    [InlineData("beguru x")]
    [InlineData("-beguru")]
    public async Task A_slug_given_with_capitals_or_other_characters_is_refused(string slug)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var refusal = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => connection.ExecuteAsync("""
            INSERT INTO taxonomy.localities (id, name_en, centroid, slug)
            VALUES (gen_random_uuid(), 'Beguru X', ST_GeogFromText('POINT(77.6 12.97)'), @slug)
            """, new { slug }, transaction));

        Assert.Equal("ck_localities_slug", refusal.ConstraintName);
    }

    [Fact]
    public async Task A_category_slug_with_capitals_is_refused()
    {
        // Migration 0038: the category check had the same case-blind match on citext as 0037 first did.
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();

        var refusal = await Assert.ThrowsAsync<Npgsql.PostgresException>(() => connection.ExecuteAsync(
            "UPDATE taxonomy.categories SET slug = 'Plumbing' WHERE slug = 'plumbing'", transaction: transaction));

        Assert.Equal("ck_categories_slug", refusal.ConstraintName);
    }
}
