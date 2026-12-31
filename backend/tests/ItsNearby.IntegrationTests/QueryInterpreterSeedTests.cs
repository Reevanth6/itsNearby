using ItsNearby.Modules.Search;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-031: query understanding in the API against the migrated seed (launch catalog, aliases, the OSM gazetteer of
/// about 1,200 localities, synonyms), loaded through Taxonomy's snapshot (01 §3.2 steps 2–6 and 8).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class QueryInterpreterSeedTests(PostgresFixture database) : IAsyncLifetime
{
    private static readonly Guid Plumbing = Guid.Parse("0193b000-0000-7000-8000-000000000011");
    private static readonly Guid Fans = Guid.Parse("0193b000-0000-7000-8000-000000000021");
    private static readonly Guid Locksmiths = Guid.Parse("0193b000-0000-7000-8000-000000001018");
    private static readonly Guid PaintingSupplies = Guid.Parse("0193b000-0000-7000-8000-000000003007");
    private static readonly Guid LocksAndDoorHardware = Guid.Parse("0193b000-0000-7000-8000-000000003015");
    private static readonly Guid Toiletries = Guid.Parse("0193b000-0000-7000-8000-000000004015");
    private static readonly Guid Whitefield = Guid.Parse("0193a000-0000-7000-8000-000000000001");
    private static readonly Guid Jayanagar = Guid.Parse("0193a000-0000-7000-8000-000000000003");

    private DatabaseApiFactory factory = null!;
    private QueryInterpreter interpreter = null!;

    public Task InitializeAsync()
    {
        factory = new DatabaseApiFactory(database.ConnectionString);
        interpreter = factory.Services.GetRequiredService<QueryInterpreter>();
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await factory.DisposeAsync();

    [Theory]
    [InlineData("ನಲ್ಲಿ ರಿಪೇರಿ")] // SRCH-02.1, TC-U-01
    [InlineData("nalli repair")]
    [InlineData("tap repair")]
    [InlineData("ನಲ್ಲಿ")] // 01 §3.2 step 6's example (migration 0018)
    [InlineData("nalli")]
    [InlineData("ಕೊಳಾಯಿ")]
    [InlineData("plumber")]
    public async Task Tap_repair_in_any_script_is_plumbing(string query)
    {
        var interpretation = await InterpretAsync(query);

        Assert.Equal(Plumbing, Assert.Single(interpretation.Categories).Id);
        Assert.Equal(QueryIntent.Service, interpretation.Intent);
    }

    [Theory]
    [InlineData("tap repair near Whitefield", "tap repair", "en")] // SRCH-03.1
    [InlineData("Whitefield alli plumber", "plumber", "kn-Latn")]
    [InlineData("ವೈಟ್\u200Cಫೀಲ್ಡ್ ಹತ್ತಿರ ಕೊಳಾಯಿ", "ಕೊಳಾಯಿ", "kn")] // typed with a ZWNJ
    public async Task A_place_in_the_query_is_the_origin(string query, string keywords, string locale)
    {
        var interpretation = await InterpretAsync(query);

        Assert.Equal(Whitefield, interpretation.Location?.LocalityId);
        Assert.Equal(1, interpretation.Location?.Confidence);
        Assert.Equal((12.9698, 77.75), (interpretation.Location!.Lat, interpretation.Location.Lon)); // the centroid
        Assert.Equal(keywords, interpretation.Normalized);
        Assert.Equal([Plumbing], interpretation.Categories.Select(category => category.Id));
        Assert.Equal(locale, interpretation.DetectedLocale);
    }

    [Fact]
    public async Task A_kannada_place_with_the_locative_suffix_is_the_origin()
    {
        var interpretation = await InterpretAsync("ಜಯನಗರದಲ್ಲಿ ಕೊಳಾಯಿ");

        Assert.Equal(Jayanagar, interpretation.Location?.LocalityId);
        Assert.Equal("ಕೊಳಾಯಿ", interpretation.Normalized);
    }

    [Fact]
    public async Task A_misspelt_place_is_offered_never_applied() // SRCH-03.1, SRCH-03.2
    {
        var interpretation = await InterpretAsync("plumber whitfield");

        Assert.Null(interpretation.Location);
        Assert.Equal(Whitefield, interpretation.LocationSuggestion?.LocalityId);
        Assert.True(interpretation.LocationSuggestion?.Confidence < 0.7);
        Assert.Equal("plumber whitfield", interpretation.Normalized); // the literal keywords
        Assert.True(interpretation.IsUncertain);
    }

    [Theory]
    [InlineData("silk saree near by", "silk saree")] // 01 §3.2 step 5a's example
    [InlineData("plumber near me", "plumber")]
    [InlineData("plumber hatra", "plumber")]
    [InlineData("plumber pakka", "plumber")] // migration 0018
    [InlineData("ಕೊಳಾಯಿ ಹತ್ತಿರ", "ಕೊಳಾಯಿ")]
    [InlineData("paint angadi", "paint")] // migration 0030: "shop" says nothing about what is wanted
    [InlineData("chicken ಅಂಗಡಿ", "chicken")]
    [InlineData("laptop repair maadtare", "laptop repair")]
    public async Task Filler_phrases_are_removed_and_never_become_a_place(string query, string keywords)
    {
        var interpretation = await InterpretAsync(query);

        Assert.Equal(keywords, interpretation.Normalized);
        Assert.Null(interpretation.Location);
        Assert.Null(interpretation.LocationSuggestion);
    }

    [Theory] // migration 0030 (ST-034, NFR-05): each word must be in a document, so each needs a form one holds
    [InlineData("friju ripeari", "ripeari", "repair")] // Kannada in Latin letters
    [InlineData("friju ripeari", "friju", "refrigerator")]
    [InlineData("ವೈರ್", "ವೈರ್", "wire")] // an English word in Kannada script
    [InlineData("LED ಬಲ್ಬ್", "ಬಲ್ಬ್", "bulb")]
    [InlineData("Asian Paints ಬಣ್ಣ", "ಬಣ್ಣ", "paints")] // a Kannada word
    [InlineData("led blub", "blub", "bulb")] // a misspelling
    [InlineData("godrej lock", "lock", "padlock")] // migration 0090 (BUG-094): a word inside a longer one
    [InlineData("godrej locks", "locks", "padlock")]
    [InlineData("pad lock", "pad lock", "padlock")]
    [InlineData("oral b brush", "brush", "toothbrush")]
    [InlineData("brushes", "brushes", "toothbrush")]
    [InlineData("paint brush", "paint brush", "paintbrush")]
    [InlineData("hair brush", "hair brush", "hairbrush")]
    public async Task A_word_no_document_holds_is_searched_with_one_that_does(
        string query, string typedWord, string otherForm)
    {
        var interpretation = await InterpretAsync(query);

        var keyword = Assert.Single(interpretation.Keywords, keyword => keyword.Text == typedWord);
        Assert.Contains(otherForm, keyword.Alternatives);
    }

    [Fact]
    public async Task Joined_and_split_words_find_the_same_category() // 01 §3.2 step 5b
    {
        var split = await InterpretAsync("tooth brush");
        var joined = await InterpretAsync("toothbrush");

        Assert.Equal(["toothbrush"], split.Keywords.Single().Alternatives);
        Assert.Equal(
            joined.Categories.Select(category => category.Id), split.Categories.Select(category => category.Id));
        Assert.Single(joined.Categories);
    }

    [Theory] // BUG-094 (migration 0090)
    [InlineData("lock")]
    [InlineData("locks")]
    [InlineData("padlock")]
    [InlineData("pad lock")]
    [InlineData("door lock")]
    public async Task A_lock_is_door_hardware(string query)
    {
        var interpretation = await InterpretAsync(query);

        Assert.Equal([LocksAndDoorHardware], interpretation.Categories.Select(category => category.Id));
    }

    [Fact]
    public async Task A_paint_brush_is_no_toothbrush_and_a_brush_may_be_either() // BUG-094
    {
        var paintBrush = await InterpretAsync("paint brush");
        var brush = await InterpretAsync("brush");

        Assert.Equal([PaintingSupplies], paintBrush.Categories.Select(category => category.Id));
        Assert.Equal(new[] { PaintingSupplies, Toiletries }.Order(),
            brush.Categories.Select(category => category.Id).Order());
    }

    [Theory] // BUG-094: who mends or opens a lock, not a lock to buy
    [InlineData("lock repair")]
    [InlineData("lock opening")]
    [InlineData("locksmith")]
    [InlineData("lock smith")]
    public async Task Work_on_a_lock_is_a_locksmiths(string query)
    {
        var interpretation = await InterpretAsync(query);

        Assert.Equal([Locksmiths], interpretation.Categories.Select(category => category.Id));
        Assert.Equal(QueryIntent.Service, interpretation.Intent);
    }

    [Fact]
    public async Task A_clock_repair_is_not_taken_for_a_lock_repair() // BUG-094: the two are alike
    {
        var interpretation = await InterpretAsync("clock repair");

        Assert.Equal(["clock", "repair"], interpretation.Keywords.Select(keyword => keyword.Text));
        Assert.Empty(interpretation.Categories);
    }

    [Fact]
    public async Task A_hyphenated_name_matches_typed_with_or_without_the_hyphen()
    {
        // 01 §3.2 step 2: "- . /" stay only inside model numbers, so "Self-drive rentals" is "self drive rentals".
        var typedWithHyphen = await InterpretAsync("self-drive rentals");
        var typedWithSpace = await InterpretAsync("self drive rentals");

        Assert.Equal(1, Assert.Single(typedWithSpace.Categories).Confidence);
        Assert.Equal(typedWithSpace.Categories, typedWithHyphen.Categories);
    }

    [Fact]
    public async Task A_product_query_is_a_product() // 01 §8 J01
    {
        var interpretation = await InterpretAsync("Havells 1200mm fan");

        Assert.Equal(QueryIntent.Product, interpretation.Intent);
        Assert.Equal([Fans], interpretation.Categories.Select(category => category.Id));
        Assert.Equal(["havells", "1200mm", "fan"], interpretation.Keywords.Select(keyword => keyword.Text));
    }

    [Theory]
    [InlineData("electrician")]
    [InlineData("ac repair")]
    [InlineData("ceiling fan")]
    [InlineData("groceries")]
    [InlineData("medical shop")]
    [InlineData("bakery")]
    [InlineData("tailor")]
    [InlineData("salon")]
    [InlineData("car wash")]
    [InlineData("mobile repair")]
    [InlineData("water purifier")]
    [InlineData("hardware shop")]
    [InlineData("jewellery")]
    [InlineData("vegetables")]
    [InlineData("biryani")]
    [InlineData("temple")]
    [InlineData("ದಿನಸಿ")]
    [InlineData("ಎಲೆಕ್ಟ್ರಿಷಿಯನ್")]
    public async Task Common_queries_name_no_place(string query)
    {
        // A gazetteer of about 1,200 villages and neighbourhoods must not turn ordinary words into an origin.
        var interpretation = await InterpretAsync(query);

        Assert.Null(interpretation.Location);
        Assert.Null(interpretation.LocationSuggestion);
    }

    private Task<QueryInterpretation> InterpretAsync(string query) =>
        interpreter.InterpretAsync(query, CancellationToken.None);
}
