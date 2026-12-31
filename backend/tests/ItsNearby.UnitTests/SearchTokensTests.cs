using System.Buffers.Text;
using System.Text;
using ItsNearby.Modules.Search;
using ItsNearby.Modules.Search.Contracts;
using static ItsNearby.UnitTests.SearchTestKit;

namespace ItsNearby.UnitTests;

/// <summary>
/// Sealed cursors and search states (ST-032; 07 SR-5, API-01.4, SRCH-06.1): opened only as issued, for 30 minutes,
/// and only for the search that issued them.
/// </summary>
public sealed class SearchTokensTests
{
    private static readonly SearchQuery Query = new()
    {
        Q = "ceiling fan",
        Lat = Origin.Lat,
        Lon = Origin.Lon,
        Filters = new SearchFilters { MinPrice = 500 }
    };

    private static readonly ResultPosition After = new(0, 0, 0.82, 1.4, Guid.CreateVersion7(), Guid.CreateVersion7());

    private readonly SettableClock clock = new();

    [Fact]
    public void A_cursor_reads_back_as_written()
    {
        var tokens = Tokens(clock);
        var requestHash = SearchTokens.RequestHashOf(Query);

        var cursor = tokens.ReadCursor(tokens.WriteCursor(new SearchCursor(requestHash, 10, Now, After, 20)));

        Assert.NotNull(cursor);
        Assert.Equal((requestHash, 10, Now, After, 20), (cursor.RequestHash, cursor.RadiusKm, cursor.RankedAt,
            cursor.After, cursor.ReturnedCount));
        Assert.Equal(Now.AddMinutes(30), cursor.ExpiresAt);
    }

    [Fact]
    public void A_cursor_keeps_the_words_of_a_second_look() // DEC-110
    {
        var tokens = Tokens(clock);
        var cursor = new SearchCursor("hash", 10, Now, After, 20);

        Assert.Equal("plumber", tokens.ReadCursor(tokens.WriteCursor(cursor with { SecondLookText = "plumber" }))
            ?.SecondLookText);
        Assert.Null(tokens.ReadCursor(tokens.WriteCursor(cursor))?.SecondLookText);
    }

    [Fact]
    public void A_search_state_reads_back_as_the_request_without_who_asked()
    {
        // SRCH-06.1: the state replays the search; whether the caller is signed in is decided by the replaying call.
        var tokens = Tokens(clock);

        var state = tokens.ReadState(tokens.WriteState(Query with { IsSignedIn = true, Cursor = "page-2" }));

        Assert.Equal(Json(Query with { Cursor = "page-2" }), Json(state));
    }

    [Fact]
    public void A_token_expires_after_its_lifetime()
    {
        var tokens = Tokens(clock);
        var cursor = tokens.WriteCursor(new SearchCursor("hash", 5, Now, After, 20));
        var state = tokens.WriteState(Query);

        clock.UtcNow = Now.AddMinutes(29);
        Assert.NotNull(tokens.ReadCursor(cursor));
        Assert.NotNull(tokens.ReadState(state));

        clock.UtcNow = Now.AddMinutes(30);
        Assert.Null(tokens.ReadCursor(cursor));
        Assert.Null(tokens.ReadState(state));
    }

    [Fact]
    public void A_changed_token_is_refused()
    {
        // 07 SR-5: a client can't move its cursor past the guest cap or change the radius by editing it.
        var tokens = Tokens(clock);
        var sealedCursor = Base64Url.DecodeFromChars(tokens.WriteCursor(new SearchCursor("hash", 5, Now, After, 20)));

        Assert.All(Enumerable.Range(0, sealedCursor.Length), position =>
        {
            var changed = sealedCursor.ToArray();
            changed[position] ^= 1;
            Assert.Null(tokens.ReadCursor(Base64Url.EncodeToString(changed)));
        });
        Assert.Null(tokens.ReadCursor(Base64Url.EncodeToString(sealedCursor.AsSpan(1))));
    }

    [Fact]
    public void Nobody_reads_the_score_out_of_a_cursor_or_a_search_state()
    {
        // DEC-104 item 2: an exact score tells whether a shop is under a serious report, which nobody is told.
        var tokens = Tokens(clock);
        var cursor = tokens.WriteCursor(new SearchCursor("hash", 5, Now, After, 20));

        foreach (var token in new[] { cursor, tokens.WriteState(Query with { Cursor = cursor }) })
        {
            var readable = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(token));
            Assert.All(["score", "0.82", "hash", "ceiling"], part => Assert.DoesNotContain(part, readable));
        }
        Assert.NotEqual(cursor, tokens.WriteCursor(new SearchCursor("hash", 5, Now, After, 20)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("long-enough-to-hold-a-nonce-and-a-tag-but-sealed-by-nobody")]
    [InlineData("a.b.c")]
    [InlineData("not*base64")]
    public void Something_that_is_not_a_token_is_refused(string token)
    {
        var tokens = Tokens(clock);

        Assert.Null(tokens.ReadCursor(token));
        Assert.Null(tokens.ReadState(token));
    }

    [Fact]
    public void A_cursor_is_not_a_search_state_nor_the_reverse()
    {
        var tokens = Tokens(clock);

        Assert.Null(tokens.ReadState(tokens.WriteCursor(new SearchCursor("hash", 5, Now, After, 20))));
        Assert.Null(tokens.ReadCursor(tokens.WriteState(Query)));
    }

    [Fact]
    public void A_token_sealed_with_another_key_is_refused()
    {
        var other = Tokens(clock, Options(change => change.StateSigningKey = new string('k', 40)));

        Assert.Null(Tokens(clock).ReadCursor(other.WriteCursor(new SearchCursor("hash", 5, Now, After, 20))));
    }

    [Fact]
    public void The_request_hash_ignores_the_page_the_language_and_the_caller()
    {
        // Page size and language may change between pages, and signing in mid-way keeps the cursor usable.
        var hash = SearchTokens.RequestHashOf(Query);

        Assert.Equal(hash, SearchTokens.RequestHashOf(Query with
        {
            Cursor = "next",
            Limit = 50,
            Lang = "kn",
            IsSignedIn = true
        }));
    }

    [Fact]
    public void The_request_hash_changes_with_anything_that_changes_the_results()
    {
        var hash = SearchTokens.RequestHashOf(Query);

        SearchQuery[] otherSearches =
        [
            Query with { Q = "table fan" }, Query with { Lat = 12.97 }, Query with { RadiusKm = 5 },
            Query with { AutoExpand = false }, Query with { Sort = SearchSort.PriceLow },
            Query with { Filters = Query.Filters with { MinPrice = 600 } },
            Query with { Filters = Query.Filters with { ResultKinds = [ResultKind.ExactOffer] } },
            Query with { QueryPlace = QueryPlaceChoice.Off }, // DEC-026 item 4
            Query with { QueryPlace = QueryPlaceChoice.Offered(TestVocabulary.Whitefield) }
        ];
        Assert.All(otherSearches, other => Assert.NotEqual(hash, SearchTokens.RequestHashOf(other)));
    }

    [Fact]
    public void Positions_order_by_place_sort_value_score_distance_branch_then_document()
    {
        // 07 SR-5 keyset and DEC-117's places: a deterministic total order, so pages never repeat or skip a result.
        var branch = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var position = new ResultPosition(ResultPlace.Business, 2, 0.5, 3, branch,
            Guid.Parse("00000000-0000-0000-0000-000000000002"));

        Assert.True(position.CompareTo(position with { Place = ResultPlace.NamedOffer }) > 0);
        Assert.True(position.CompareTo(position with { SortValue = 3 }) < 0);
        Assert.True(position.CompareTo(position with { Score = 0.6 }) > 0);
        Assert.True(position.CompareTo(position with { DistanceKm = 2 }) > 0);
        Assert.True(position.CompareTo(position with { BranchId = Guid.Parse("00000000-0000-0000-0000-000000000003") })
            < 0);
        Assert.True(position.CompareTo(position with { Id = Guid.Parse("00000000-0000-0000-0000-000000000001") }) > 0);
        Assert.Equal(0, position.CompareTo(position with { }));
        Assert.Throws<ArgumentNullException>(() => position.CompareTo(null));
    }
}
