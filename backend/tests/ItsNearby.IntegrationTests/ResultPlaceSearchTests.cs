using System.Text.Json;
using Dapper;
using ItsNearby.Modules.Search;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// DEC-117 (ST-060 design §23.18) against Postgres: an offer that names what was asked for, the businesses of that
/// kind, what is only related, and what may sell it, in that order; and the cut keeps the same order.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ResultPlaceSearchTests(PostgresFixture database) : SearchApiTestBase(database)
{
    private static readonly SearchDocumentFacts NamedFan = OfferAt(1, "Havells ceiling fan");
    private static readonly SearchDocumentFacts NamedElsewhere = OfferAt(1.1, "Havells ceiling fan regulator", Kirana);
    private static readonly SearchDocumentFacts OtherWordOnly = OfferAt(1.2, "Havells Festiva");
    private static readonly SearchDocumentFacts CategoryOnly = OfferAt(1.3, "Orient Aeroquiet");
    private static readonly SearchDocumentFacts DescribedElsewhere =
        OfferAt(1.4, "Sona Masoori rice", Kirana) with { Description = "Beside the Havells ceiling fan shop" };
    private static readonly SearchDocumentFacts MisspeltElsewhere = OfferAt(1.5, "Havels ceilling fann", Kirana);

    private static readonly SearchDocumentFacts FanShop = BranchAt(2, "Ravi Electricals", Fans);
    private static readonly SearchDocumentFacts VisitingFitter = Visiting(BranchAt(2.1, "Fan Fitters", Fans));
    private static readonly SearchDocumentFacts NamedShop = BranchAt(2.2, "Havells Ceiling Fan Gallery", Plumbing);
    private static readonly SearchDocumentFacts DescribedShop =
        BranchAt(2.3, "Ganesh Stores", Kirana) with { Description = "Next to the Havells ceiling fan gallery" };

    [Fact]
    public async Task A_plumber_comes_before_a_grocers_offers_that_only_mention_plumbing()
    {
        // Q6: "plumber" gave a grocer's tap fitting first and the plumber next door fourth.
        var tapFitting = OfferAt(0.2, "Tap and pipe fitting", Plumbing);
        var rice = OfferAt(0.2, "Sona Masoori rice", Kirana) with { Description = "Ask our plumber upstairs" };
        var namedVisit = OfferAt(4, "Plumber home visit", Plumbing);
        var plumber = BranchAt(3, "Manjunatha Works", Plumbing);
        await SeedAsync([tapFitting, rice, namedVisit], [plumber]);
        using var api = Api();
        using var client = api.CreateClient();

        var answer = await SearchAsync(client, Near("plumber"));

        Assert.Equal([namedVisit.Id, plumber.Id, tapFitting.Id, rice.Id], IdsOf(answer));
        Assert.Equal(["NAMED", "BUSINESS", "RELATED", "RELATED"], GroupsOf(answer));
        Assert.Equal(["EXACT_OFFER", "PROVIDER", "EXACT_OFFER", "EXACT_OFFER"], KindsOf(answer));
    }

    [Fact]
    public async Task The_next_page_goes_on_where_the_places_ended()
    {
        var plumbers = Enumerable.Range(1, 3).Select(km => BranchAt(km, $"Works {km}", Plumbing)).ToList();
        var fittings = Enumerable.Range(1, 3).Select(km => OfferAt(km, $"Pipe fitting {km}", Plumbing)).ToList();
        await SeedAsync(fittings, plumbers);
        using var api = Api();
        using var client = api.CreateClient();

        var first = await SearchAsync(client, Near("plumber", "&limit=4"));
        var second = await SearchAsync(client, Near("plumber", "&limit=4&cursor="
            + Uri.EscapeDataString(first.GetProperty("nextCursor").GetString()!)));

        Assert.Equal([.. plumbers.Select(plumber => plumber.Id), .. fittings.Select(fitting => fitting.Id)],
            IdsOf(first).Concat(IdsOf(second)));
        Assert.Equal(["RELATED", "RELATED"], GroupsOf(second));
    }

    [Fact]
    public async Task The_cut_and_the_ranking_give_every_document_the_same_place()
    {
        // The rule is written twice, in SQL for the cut and in C#: this is what keeps the two the same.
        await SeedFansAsync();
        var fans = PlanFor(["ceiling", "fan"]) with { Categories = [new PlannedCategory(Guid.Parse(Fans), 1)] };
        var havells = fans with { Keywords = [["havells"], ["fan"]], OtherKeywords = [["havells"]] };
        var words = PlanFor(["havells", "ceiling", "fan"]);
        SearchPlan[] searches =
        [
            fans, havells, words,
            fans with { IsProductSearch = true }, havells with { IsProductSearch = true },
            words with { IsProductSearch = true }, havells with { AsksForShop = true, IsProductSearch = true },
            havells with { ComparesPrices = true },
            PlanOfOnlyAPlace() with { FilterCategoryIds = [Guid.Parse(Fans)] },
            PlanOfOnlyAPlace() with { FilterCategoryIds = [Guid.Parse(Fans)], IsProductSearch = true }
        ];

        var seen = new HashSet<ResultPlace>();
        foreach (var plan in searches)
        {
            var places = ResultPlaces.Of(plan);
            var rows = await CandidatesWithPlacesAsync(plan);
            Assert.NotEmpty(rows);
            Assert.All(rows, row => Assert.Equal(places.PlaceOf(row.Candidate), row.CutBy));
            seen.UnionWith(rows.Select(row => row.CutBy));
        }

        Assert.Equal(Enum.GetValues<ResultPlace>(), seen.Order());
    }

    [Fact]
    public async Task Each_document_has_the_place_its_words_and_categories_give_it()
    {
        // The parity test says that both rules agree; this one, on what.
        await SeedFansAsync();
        var havells = PlanFor(["havells", "ceiling", "fan"]) with
        {
            Categories = [new PlannedCategory(Guid.Parse(Fans), 1)],
            OtherKeywords = [["havells"]]
        };

        var places = (await CandidatesWithPlacesAsync(havells)).ToDictionary(row => row.Candidate.Id, row => row.CutBy);

        Assert.Equal(new Dictionary<Guid, ResultPlace>
        {
            [NamedFan.Id] = ResultPlace.NamedOffer,
            [NamedElsewhere.Id] = ResultPlace.NamedOffer,
            [OtherWordOnly.Id] = ResultPlace.NamedOffer,
            [CategoryOnly.Id] = ResultPlace.RelatedOffer,
            [DescribedElsewhere.Id] = ResultPlace.LooselyRelated,
            [MisspeltElsewhere.Id] = ResultPlace.LooselyRelated,
            [FanShop.Id] = ResultPlace.Business,
            [VisitingFitter.Id] = ResultPlace.Business,
            [NamedShop.Id] = ResultPlace.Business,
            [DescribedShop.Id] = ResultPlace.LooselyRelated
        }, places);
    }

    [Fact]
    public async Task The_cut_never_drops_a_business_for_offers_that_are_only_related()
    {
        // 07 SR-2 step 3: at most so many candidates are read. Offers first, as it was, left no plumber here.
        var fittings = Enumerable.Range(1, 4).Select(km => OfferAt(km / 10.0, $"Pipe fitting {km}", Plumbing)).ToList();
        var plumber = BranchAt(4, "Manjunatha Works", Plumbing);
        await SeedAsync(fittings, [plumber]);
        var plan = PlanFor(["plumber"]) with { Categories = [new PlannedCategory(Guid.Parse(Plumbing), 1)] };

        var rows = await CandidatesWithPlacesAsync(plan, new SearchOptions { RankCandidateLimit = 3 });

        Assert.Equal([plumber.Id, fittings[0].Id, fittings[1].Id], rows.Select(row => row.Candidate.Id));
    }

    [Fact]
    public async Task The_words_are_worked_out_once_however_often_the_query_mentions_them()
    {
        // ST-060 design §23.18: Postgres planned a copy of the words' sub-query for each mention of them.
        var plan = PlanFor(["havells", "fan"]) with { OtherKeywords = [["havells"]] };
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var reader = new PostgresSearchDocumentReader(connection, plan, new SearchOptions());
        var command = reader.CandidatesCommand(5, CancellationToken.None);

        var lines = await connection.QueryAsync<string>(new CommandDefinition("EXPLAIN " + command.CommandText,
            command.Parameters));

        // One finds the documents through the index; the other two are the words and the other words of the score. It
        // was 12. "keyword" is the alias in SearchSql's sub-query: rename the two together.
        Assert.Equal(3, lines.Count(line => line.Contains("Function Scan on jsonb_array_elements keyword",
            StringComparison.Ordinal)));
    }

    private Task SeedFansAsync() => SeedAsync(
        [NamedFan, NamedElsewhere, OtherWordOnly, CategoryOnly, DescribedElsewhere, MisspeltElsewhere],
        [FanShop, VisitingFitter, NamedShop, DescribedShop]);

    /// <summary>A search for these words, which name no category.</summary>
    private static SearchPlan PlanFor(string[] words) => PlanOfOnlyAPlace() with
    {
        Keywords = [.. words.Select(word => (IReadOnlyList<string>)[word])],
        TypedKeywords = words
    };

    /// <summary>The candidates within 5 km in the order they were cut, each with the place SQL gave it.</summary>
    private async Task<List<(SearchCandidate Candidate, ResultPlace CutBy)>> CandidatesWithPlacesAsync(SearchPlan plan,
        SearchOptions? options = null)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        await using var reader = new PostgresSearchDocumentReader(connection, plan, options ?? new SearchOptions());
        var candidates = await reader.FindCandidatesAsync(5, CancellationToken.None);
        var places = (await connection.QueryAsync<(int Place, Guid Id)>(reader.CandidatesCommand(5,
            CancellationToken.None))).ToDictionary(row => row.Id, row => (ResultPlace)row.Place);
        return candidates.Select(candidate => (candidate, places[candidate.Id])).ToList();
    }

    private static List<string?> GroupsOf(JsonElement answer) =>
        ResultsOf(answer).Select(card => card.GetProperty("group").GetString()).ToList();
}
