using ItsNearby.Modules.Taxonomy;

namespace ItsNearby.UnitTests;

/// <summary>
/// Locality search in memory (API-20.7, ST-024): DEC-014's order, rule by rule. The integration tests
/// (<c>LocationApiTests</c>) check the same order on the real gazetteer.
/// </summary>
public sealed class LocalityIndexTests
{
    private static readonly LocalityRow Koramangala = Locality("00000000-0000-0000-0000-000000000001",
        "Koramangala", "ಕೋರಮಂಗಲ", "SUBURB", isPriority: true, aliases: ["kormangala"]);
    private static readonly LocalityRow Koralur = Locality("00000000-0000-0000-0000-000000000002",
        "Koralur", null, "VILLAGE");
    private static readonly LocalityRow Halasuru = Locality("00000000-0000-0000-0000-000000000003",
        "Halasuru", "ಹಲಸೂರು", "SUBURB", aliases: ["Ulsoor"]);
    private static readonly LocalityRow HalTownship = Locality("00000000-0000-0000-0000-000000000004",
        "HAL Township", null, "NEIGHBOURHOOD");
    // The ids differ in the first byte: a signed comparison would put 8… first; Postgres puts it last.
    private static readonly LocalityRow VinayakaLayoutWest = Locality("80000000-0000-0000-0000-000000000006",
        "Vinayaka Layout", null, "NEIGHBOURHOOD", areaId: Halasuru.Id);
    private static readonly LocalityRow VinayakaLayoutEast = Locality("00000000-0000-0000-0000-000000000005",
        "Vinayaka Layout", null, "NEIGHBOURHOOD", areaId: Koralur.Id, slug: "vinayaka-layout-2");
    private static readonly LocalityRow OldAirportRoad = Locality("00000000-0000-0000-0000-000000000007",
        "Old Airport Road", null, "LOCALITY");

    private static readonly LocalityIndex Index = new(
        [Koralur, HalTownship, Koramangala, Halasuru, VinayakaLayoutWest, VinayakaLayoutEast, OldAirportRoad],
        misspellingThreshold: 0.3);

    [Theory]
    [InlineData("kormangala", "Koramangala")] // an alias, exactly
    [InlineData("KORAMANGALA", "Koramangala")] // case does not matter
    [InlineData("kora", "Koramangala")] // a priority neighbourhood before the village Koralur
    [InlineData("hal", "Halasuru")] // a suburb before a neighbourhood
    [InlineData("koramangla", "Koramangala")] // a typo no alias holds
    [InlineData("ulsoor", "Halasuru")]
    [InlineData("ಹಲಸೂರು", "Halasuru")]
    public void The_likeliest_place_comes_first(string query, string expected)
    {
        Assert.Equal(expected, Index.Search(query, "en", 20)[0].Name);
    }

    [Fact]
    public void An_exact_name_comes_before_names_that_only_start_with_it()
    {
        var index = new LocalityIndex([HalTownship, Locality("00000000-0000-0000-0000-000000000010", "HAL",
            null, "HAMLET")], misspellingThreshold: 0.3);

        Assert.Equal(["HAL", "HAL Township"], index.Search("hal", "en", 20).Select(item => item.Name));
    }

    [Fact]
    public void A_name_that_starts_with_the_query_comes_before_one_that_contains_it()
    {
        // The hamlet would come last by kind; starting with the query puts it first.
        var index = new LocalityIndex([VinayakaLayoutWest, Halasuru,
            Locality("00000000-0000-0000-0000-000000000013", "Layout Colony", null, "HAMLET")], 0.3);

        Assert.Equal(["Layout Colony", "Vinayaka Layout"], index.Search("layout", "en", 20).Select(item => item.Name));
    }

    [Fact]
    public void A_name_that_only_contains_the_query_is_found()
    {
        Assert.Equal(["Old Airport Road"], Index.Search("airport", "en", 20).Select(item => item.Name));
    }

    [Fact]
    public void Ties_are_broken_by_the_english_name_whatever_its_case()
    {
        var index = new LocalityIndex([
            Locality("00000000-0000-0000-0000-000000000014", "BTM Layout", null, "SUBURB"),
            Locality("00000000-0000-0000-0000-000000000015", "Baiyyappanahalli", null, "SUBURB")
        ], misspellingThreshold: 0.3);

        Assert.Equal(["Baiyyappanahalli", "BTM Layout"], index.Search("", "en", 20).Select(item => item.Name));
    }

    [Fact]
    public void An_unknown_kind_fails_the_load()
    {
        LocalityRow[] rows = [Locality("00000000-0000-0000-0000-000000000016", "Somewhere", null, "CITY")];

        var failure = Assert.Throws<InvalidOperationException>(() => new LocalityIndex(rows, 0.3));

        Assert.Contains("unknown kind CITY", failure.Message);
    }

    [Fact]
    public void An_unknown_area_fails_the_load()
    {
        LocalityRow[] rows =
            [Locality("00000000-0000-0000-0000-000000000017", "Somewhere", null, "HAMLET", areaId: Guid.Empty)];

        var failure = Assert.Throws<InvalidOperationException>(() => new LocalityIndex(rows, 0.3));

        Assert.Contains("unknown area", failure.Message);
    }

    [Fact]
    public void Among_names_that_only_contain_the_query_the_closer_spelling_comes_first()
    {
        var index = new LocalityIndex([
            Locality("00000000-0000-0000-0000-000000000011", "Big Banashankari Extension Stage", null, "SUBURB"),
            Locality("00000000-0000-0000-0000-000000000012", "Old Banashankari", null, "HAMLET")
        ], misspellingThreshold: 0.3);

        Assert.Equal(["Old Banashankari", "Big Banashankari Extension Stage"],
            index.Search("banashankari", "en", 20).Select(item => item.Name));
    }

    [Fact]
    public void An_empty_query_lists_priority_neighbourhoods_then_broader_kinds()
    {
        Assert.Equal(["Koramangala", "Halasuru", "HAL Township", "Vinayaka Layout", "Vinayaka Layout",
            "Old Airport Road", "Koralur"], Index.Search("", "en", 20).Select(item => item.Name));
    }

    [Fact]
    public void Same_names_and_ranks_are_ordered_by_id_as_postgres_orders_uuids()
    {
        Assert.Equal([VinayakaLayoutEast.Id, VinayakaLayoutWest.Id],
            Index.Search("vinayaka layout", "en", 20).Select(item => item.Id));
    }

    [Theory]
    [InlineData("%")]
    [InlineData("_")]
    [InlineData("zzzz")]
    public void Nothing_matches_a_query_no_name_holds(string query)
    {
        Assert.Empty(Index.Search(query, "en", 20));
    }

    [Fact]
    public void At_most_the_limit_comes_back()
    {
        Assert.Equal(2, Index.Search("", "en", 2).Count);
    }

    [Fact]
    public void Names_and_areas_come_in_kannada_where_the_gazetteer_has_them()
    {
        var items = Index.Search("vinayaka layout", "kn", 20);

        Assert.Equal(["Vinayaka Layout", "Vinayaka Layout"], items.Select(item => item.Name));
        Assert.Equal(["Koralur", "ಹಲಸೂರು"], items.Select(item => item.Area));
        Assert.Equal("ಕೋರಮಂಗಲ", Index.Search("kora", "kn", 20)[0].Name);
    }

    [Fact]
    public void An_item_carries_the_centroid_and_no_area_when_it_has_none()
    {
        var item = Index.Search("koramangala", "en", 20)[0];

        Assert.Equal(Koramangala.Id, item.Id);
        Assert.Equal(new Coordinates(12.9, 77.6), item.Centroid);
        Assert.Null(item.Area);
    }

    private static LocalityRow Locality(string id, string nameEn, string? nameKn, string kind,
        bool isPriority = false, string[]? aliases = null, Guid? areaId = null, string? slug = null) => new()
        {
            Id = Guid.Parse(id),
            NameEn = nameEn,
            NameKn = nameKn,
            Slug = slug ?? SlugOf(nameEn),
            Aliases = aliases ?? [],
            Lat = 12.9,
            Lon = 77.6,
            AreaId = areaId,
            Kind = kind,
            IsPriorityNeighborhood = isPriority
        };

    private static string SlugOf(string nameEn) => nameEn.ToLowerInvariant().Replace(' ', '-');

    [Fact]
    public void A_locality_is_found_by_its_slug_in_any_case_and_named_in_the_language_asked()
    {
        // ST-042: the category × locality pages look the locality up by its URL key; slugs are citext (0037).
        var index = new LocalityIndex([Koramangala, Koralur], misspellingThreshold: 0.3);

        var english = index.FindBySlug("KORAMANGALA", "en");
        var kannada = index.FindBySlug("koramangala", "kn");

        Assert.Equal((Koramangala.Id, "Koramangala", "koramangala"), (english!.Id, english.Name, english.Slug));
        Assert.Equal(Koramangala.NameKn, kannada!.Name);
    }

    [Fact]
    public void An_unknown_slug_finds_no_locality()
    {
        var index = new LocalityIndex([Koramangala], misspellingThreshold: 0.3);

        Assert.Null(index.FindBySlug("nowhere", "en"));
    }
}
