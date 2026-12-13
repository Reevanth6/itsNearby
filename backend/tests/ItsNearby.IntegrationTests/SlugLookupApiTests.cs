using System.Net;
using static ItsNearby.IntegrationTests.JsonResponses;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-042 (architect review §11 q1, DEC-035): the guest lookups by slug that the web's category and locality pages
/// use, served from the in-memory taxonomy, against the migrated database.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SlugLookupApiTests(PostgresFixture database)
{
    private const string BharatanatyamId = "0193b000-0000-7000-8000-000000005002";
    private const string PublicCacheControl = "public, max-age=300";

    [Fact]
    public async Task A_category_is_found_by_its_slug_with_the_same_detail_as_by_its_id()
    {
        // ST-042: the web's category pages look categories up by slug; slugs are citext (03 §3.3).
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var byId = await JsonOfAsync(await client.GetAsync($"/v1/categories/{BharatanatyamId}?lang=kn"));
        var bySlug = await client.GetAsync("/v1/categories/by-slug/Bharatanatyam?lang=kn");

        Assert.Equal(PublicCacheControl, bySlug.Headers.CacheControl?.ToString());
        Assert.Equal(byId.ToString(), (await JsonOfAsync(bySlug)).ToString());
    }

    [Fact]
    public async Task An_unknown_category_or_locality_slug_is_404_and_not_cached()
    {
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var category = await client.GetAsync("/v1/categories/by-slug/no-such-category");
        var locality = await client.GetAsync("/v1/localities/by-slug/no-such-locality");

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (category.StatusCode, locality.StatusCode));
        Assert.Equal(("not_found", "not_found"), (await CodeOfAsync(category), await CodeOfAsync(locality)));
        Assert.Equal((null, null), (category.Headers.CacheControl, locality.Headers.CacheControl));
    }

    [Fact]
    public async Task A_locality_is_found_by_its_slug_and_named_in_kannada_when_asked()
    {
        // ST-042, migration 0037: the slug of "Jayanagar 6th Block" is its English name in lowercase words.
        await using var factory = CreateFactory();
        var client = factory.CreateClient();

        var english = await client.GetAsync("/v1/localities/by-slug/jayanagar-6th-block");
        var kannada = await JsonOfAsync(await client.GetAsync("/v1/localities/by-slug/jayanagar-6th-block?lang=kn"));

        Assert.Equal(PublicCacheControl, english.Headers.CacheControl?.ToString());
        var locality = await JsonOfAsync(english);
        Assert.Equal(("Jayanagar 6th Block", "jayanagar-6th-block"),
            (locality.GetProperty("name").GetString(), locality.GetProperty("slug").GetString()));
        Assert.Equal("ಜಯನಗರ ಆರನೇ ಬಡಾವಣೆ", kannada.GetProperty("name").GetString());
    }

    private DatabaseApiFactory CreateFactory() => new(database.ConnectionString);
}
