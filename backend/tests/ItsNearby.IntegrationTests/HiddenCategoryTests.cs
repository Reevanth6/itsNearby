using System.Net;
using Dapper;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.Extensions.DependencyInjection;
using static ItsNearby.IntegrationTests.JsonResponses;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-103 (DEC-122; 08 §5 Q4): lawyers and notaries are hidden for now, on the migrated catalog (migration 0092). No
/// list, page or search names them; their rows stay, so showing them again is one UPDATE.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class HiddenCategoryTests(PostgresFixture database) : IAsyncLifetime
{
    private const string Lawyers = "0193b000-0000-7000-8000-000000016003";
    private const string Notary = "0193b000-0000-7000-8000-000000016004";

    private DatabaseApiFactory factory = null!;

    public Task InitializeAsync()
    {
        factory = new DatabaseApiFactory(database.ConnectionString);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await factory.DisposeAsync();

    [Theory]
    [InlineData(Lawyers)]
    [InlineData(Notary)]
    public async Task A_hidden_category_has_no_page_and_no_results_of_its_own(string id)
    {
        var client = factory.CreateClient();

        var page = await client.GetAsync($"/v1/categories/{id}");
        var results = await client.GetAsync($"/v1/search?categoryId={id}&lat=12.9250&lng=77.5938");

        Assert.Equal(HttpStatusCode.NotFound, page.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, results.StatusCode);
    }

    [Fact]
    public async Task The_list_of_its_cluster_leaves_it_out_and_keeps_its_neighbours()
    {
        var listed = await ItemsOfAsync(await factory.CreateClient()
            .GetAsync("/v1/categories?cluster=PROFESSIONAL_SERVICES"));

        var slugs = listed.Select(item => item.GetProperty("slug").GetString()).ToList();
        Assert.DoesNotContain("lawyers-advocates", slugs);
        Assert.DoesNotContain("notary", slugs);
        Assert.Contains("ca-tax-gst-filing", slugs);
        Assert.Contains("architects", slugs);
    }

    [Theory]
    [InlineData("lawyer")]
    [InlineData("lawyers near me")]
    [InlineData("advocate in jayanagar")]
    [InlineData("legal advice")]
    [InlineData("vakeelaru")]
    [InlineData("ವಕೀಲರು")]
    [InlineData("notary")]
    [InlineData("notary public")]
    [InlineData("affidavit")]
    public async Task Its_words_find_it_in_no_list_and_name_no_category_in_a_search(string query)
    {
        var found = await ItemsOfAsync(await factory.CreateClient()
            .GetAsync($"/v1/categories?q={Uri.EscapeDataString(query)}"));
        var read = await ReadAsync(query);

        // "Notary public" may still list "Public speaking", by the word they share.
        Assert.DoesNotContain(found, item => item.GetProperty("id").GetString() is Lawyers or Notary);
        Assert.Empty(await SlugsOfAsync(read));
    }

    [Theory]
    [InlineData("rent agreement")]
    [InlineData("house rent agreement")]
    public async Task A_rent_agreement_is_a_paper_not_a_home(string query)
    {
        // 0073 had it under Notary. Without that, "house rent" would answer with PGs and hostels.
        var read = await ReadAsync(query);

        Assert.Equal(["documentation-agents"], await SlugsOfAsync(read));
        Assert.Equal(new RentalQuery(IsHome: false), read.Rental);
    }

    [Fact]
    public async Task Its_rows_stay_and_what_other_modules_read_leaves_it_out()
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();

        var counts = await connection.QuerySingleAsync<(long Names, long Terms, long Ancestors)>("""
            SELECT (SELECT count(*) FROM taxonomy.category_translations WHERE category_id = ANY(@ids)),
                   (SELECT count(*) FROM taxonomy.v_public_category_terms WHERE category_id = ANY(@ids)),
                   (SELECT count(*) FROM taxonomy.v_public_category_ancestors WHERE category_id = ANY(@ids))
            """, new { ids = new[] { Guid.Parse(Lawyers), Guid.Parse(Notary) } });

        Assert.Equal((4L, 0L, 0L), counts);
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
