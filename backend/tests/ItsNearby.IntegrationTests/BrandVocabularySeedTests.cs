using ItsNearby.Modules.Search;
using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-060 design §23.14 item 3 (search-relevance SR-1): the curated BRAND synonyms of migration 0064, as the API
/// loads them, name the query's brand for the exact-model path, and the suggestions offer them.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BrandVocabularySeedTests(PostgresFixture database) : IAsyncLifetime
{
    private DatabaseApiFactory factory = null!;

    public Task InitializeAsync()
    {
        factory = new DatabaseApiFactory(database.ConnectionString);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await factory.DisposeAsync();

    private Task<QueryInterpretation> InterpretAsync(string query) =>
        factory.Services.GetRequiredService<QueryInterpreter>().InterpretAsync(query, CancellationToken.None);

    [Fact]
    public async Task A_seeded_brand_and_a_model_number_make_the_exact_model_key()
    {
        var interpretation = await InterpretAsync("havells hs1200");

        Assert.Equal(new InterpretedBrand("Havells", "havells", 1), interpretation.Brand);
        Assert.Equal(["havells|hs1200|"], interpretation.ModelKeys);
    }

    [Fact]
    public async Task A_seeded_misspelling_names_the_brand_and_is_looked_up_as_typed_too()
    {
        var interpretation = await InterpretAsync("havels hs1200");

        Assert.Equal(new InterpretedBrand("Havells", "havels", 1), interpretation.Brand);
        Assert.Equal(["havells|hs1200|", "havels|hs1200|"], interpretation.ModelKeys);
    }

    [Fact]
    public async Task A_measure_with_a_brand_is_no_model() // 01 §8 J01
    {
        var interpretation = await InterpretAsync("Havells 1200mm fan");

        Assert.Equal("Havells", interpretation.Brand?.Name);
        Assert.Empty(interpretation.ModelKeys);
    }

    [Fact]
    public async Task Only_anchor_also_names_something_else_in_the_vocabulary()
    {
        // The seed check of §23.14 item 3: no brand term or misspelling may match a category, locality, filler or other
        // synonym unnoticed. "anchor" is an alias of "Magicians & anchors": listed for the owner (developer notes).
        var vocabulary = await factory.Services.GetRequiredService<QueryVocabularyCache>()
            .GetAsync(CancellationToken.None);

        var collisions = vocabulary.Source.Synonyms
            .Where(synonym => synonym.Kind == SynonymKinds.Brand)
            .Select(synonym => QueryText.Normalize(synonym.Term))
            .Where(term => vocabulary.Categories.MatchExactOrSound(term).Count > 0
                || vocabulary.Localities.MatchExactOrSound(term).Count > 0
                || vocabulary.Fillers.MatchExactOrSound(term).Count > 0
                || vocabulary.Expansions.MatchExactOrSound(term)
                    .Any(match => match.Payload.Kind != SynonymKinds.Brand))
            .ToList();

        Assert.Equal(["anchor"], collisions);
        Assert.True(vocabulary.Source.Synonyms.Count(synonym => synonym.Kind == SynonymKinds.Brand) >= 60);
    }

    [Fact]
    public async Task A_brand_that_starts_a_place_name_is_the_brand_alone_and_the_place_with_its_whole_name()
    {
        // Nandini (the dairy) and Nandini Layout (0016).
        var brand = await InterpretAsync("nandini milk");
        var place = await InterpretAsync("nandini layout milk");

        Assert.Equal(("Nandini", null, null), (brand.Brand?.Name, brand.Location, brand.LocationSuggestion));
        Assert.Equal("Nandini Layout", place.Location?.NameEn);
    }

    [Fact]
    public async Task The_suggestions_complete_a_misspelt_brand_to_its_name()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/v1/search/suggestions?q=havel&lang=en");

        var suggestions = (await JsonResponses.JsonOfAsync(response)).GetProperty("suggestions").EnumerateArray()
            .Select(suggestion => (suggestion.GetProperty("text").GetString(), suggestion.GetProperty("kind")
                .GetString())).ToList();
        Assert.Contains(("Havells", "BRAND"), suggestions);
    }
}
