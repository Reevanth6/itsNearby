using ItsNearby.Modules.Search;
using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>ST-113 (RENT-09, RENT-10): everyday rental words on the migrated catalog (migration 0073).</summary>
[Collection(PostgresCollection.Name)]
public sealed class RentalQuerySeedTests(PostgresFixture database) : IAsyncLifetime
{
    private const string Homes = "pg-hostels service-apartments-guest-houses";

    private DatabaseApiFactory factory = null!;

    public Task InitializeAsync()
    {
        factory = new DatabaseApiFactory(database.ConnectionString);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await factory.DisposeAsync();

    [Theory]
    [InlineData("bike on rent", "self-drive-rentals")]
    [InlineData("car rent", "self-drive-rentals")]
    [InlineData("scooty rent", "self-drive-rentals")]
    [InlineData("rent a two wheeler", "self-drive-rentals")]
    [InlineData("costume on hire", "costume-ethnic-wear-rental")]
    [InlineData("lehenga on rent", "costume-ethnic-wear-rental")]
    [InlineData("sofa on rent", "furniture-appliance-rental")]
    [InlineData("fridge for rent", "furniture-appliance-rental")]
    [InlineData("washing machine rental", "furniture-appliance-rental")]
    [InlineData("projector on rent", "event-equipment-rental")]
    [InlineData("chair on rent", "tent-shamiana-chairs event-equipment-rental")]
    [InlineData("wheelchair on rent", "medical-equipment")]
    [InlineData("meeting room on rent", "co-working-spaces")]
    [InlineData("house rent agreement", "documentation-agents")] // Notary is hidden (0092)
    [InlineData("house on rent", Homes, true)]
    [InlineData("flat for rent", Homes, true)]
    [InlineData("2 bhk house for rent in whitefield", Homes, true)]
    public async Task A_rental_word_finds_who_rents_it_out(string query, string slugs, bool isHome = false)
    {
        var read = await ReadAsync(query);

        Assert.Equal(slugs.Split(' '), await SlugsOfAsync(read));
        Assert.Equal(new RentalQuery(isHome), read.Rental);
    }

    [Theory]
    [InlineData("self drive", "self-drive-rentals")]
    [InlineData("driver on hire", "personal-drivers")]
    [InlineData("car driver on hire", "personal-drivers")]
    [InlineData("guest house on rent", "service-apartments-guest-houses")]
    [InlineData("party hall on rent", "function-party-halls")]
    [InlineData("house broker", "real-estate-agents")] // DEC-090 item 2: agents by their own name only
    [InlineData("sofa", "furniture")]
    public async Task Anything_else_is_read_as_before(string query, string slug)
    {
        var read = await ReadAsync(query);

        Assert.Equal([slug], await SlugsOfAsync(read));
        Assert.Null(read.Rental);
    }

    [Fact]
    public async Task Every_term_is_stored_as_queries_are_normalised()
    {
        // Rental words match by exact text only, so a row written another way would never match.
        var vocabulary = await factory.Services.GetRequiredService<ISearchVocabularySource>()
            .GetAsync(CancellationToken.None);
        var terms = vocabulary.Synonyms.Where(synonym => synonym.Kind == SynonymKinds.Rental)
            .Select(synonym => synonym.Term)
            .Concat(vocabulary.Categories.SelectMany(category => category.RentedItems).Select(item => item.Term))
            .ToList();

        Assert.True(terms.Count > 100);
        Assert.All(terms, term => Assert.Equal(QueryText.Normalize(term), term));
    }

    private Task<QueryInterpretation> ReadAsync(string query) =>
        factory.Services.GetRequiredService<QueryInterpreter>().InterpretAsync(query, CancellationToken.None);

    private async Task<string[]> SlugsOfAsync(QueryInterpretation read)
    {
        var vocabulary = await factory.Services.GetRequiredService<ISearchVocabularySource>()
            .GetAsync(CancellationToken.None);
        var slugs = vocabulary.Categories.ToDictionary(category => category.Id, category => category.Slug);
        return [.. read.Categories.Select(category => slugs[category.Id])];
    }
}
