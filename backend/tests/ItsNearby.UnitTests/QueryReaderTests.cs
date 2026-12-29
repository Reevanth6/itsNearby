using ItsNearby.Modules.Search;
using Microsoft.Extensions.Logging;

namespace ItsNearby.UnitTests;

/// <summary>07 SR-7: a search whose words cannot be read is a plain keyword search, never an error.</summary>
public sealed class QueryReaderTests : IDisposable
{
    private readonly MetricCapture metrics = new();
    private readonly MessageLogger<QueryReader> logger = new();

    public void Dispose() => metrics.Dispose();

    [Fact]
    public void Words_the_interpreter_reads_are_answered_as_it_read_them()
    {
        var read = new QueryReader(new SearchQueryOptions(), new SearchMetrics(metrics.Factory), logger)
            .Read("plumber near whitefield", TestVocabulary.Prepared, placeChoice: null);

        Assert.NotNull(read.Location);
        Assert.Empty(logger.Entries);
        Assert.Equal(0, metrics.Sum(SearchMetrics.InterpretationFailures));
    }

    [Fact]
    public void A_failure_leaves_the_plain_words_and_is_counted()
    {
        var read = FailingReader().Read("Havells Fan, 1200mm!", TestVocabulary.Prepared, placeChoice: null);

        Assert.Equal(["havells", "fan", "1200mm"], read.Keywords.Select(keyword => keyword.Text));
        Assert.All(read.Keywords, keyword => Assert.Empty(keyword.Alternatives));
        Assert.Equal(("Havells Fan, 1200mm!", "havells fan 1200mm"), (read.Raw, read.Normalized));
        Assert.Equal((QueryIntent.Mixed, 0d), (read.Intent, read.IntentConfidence));
        Assert.Empty(read.Categories);
        Assert.False(read.IsUncertain);
        Assert.Equal(1, metrics.Sum(SearchMetrics.InterpretationFailures));
    }

    [Fact]
    public void The_log_names_the_failure_and_never_what_was_typed()
    {
        // ARC-09.1: an exception's message may repeat the words.
        FailingReader().Read("call 9876543210", TestVocabulary.Prepared, placeChoice: null);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal((LogLevel.Error, false), (entry.Level, entry.HasException));
        Assert.Contains("System.InvalidOperationException", entry.Message);
        Assert.Contains(nameof(QueryReaderTests), entry.Message);
        Assert.DoesNotContain("9876543210", entry.Message);
    }

    [Theory]
    [InlineData("plumber near whitefield", true)]
    [InlineData("ವೈಟ್ಫೀಲ್ಡ್ ನಲ್ಲಿ ರಿಪೇರಿ", true)]
    [InlineData("havells koramangla 12", false)] // only offered, so a search of it doesn't start there
    [InlineData("ceiling fan", false)]
    [InlineData("?!", false)]
    public void The_place_alone_is_the_one_a_search_of_the_words_starts_from(string raw, bool isPlaceNamed) // SRCH-03.1
    {
        var reader = new QueryReader(new SearchQueryOptions(), new SearchMetrics(metrics.Factory), logger);

        var place = reader.PlaceIn(raw, TestVocabulary.Prepared);

        Assert.Equal(reader.Read(raw, TestVocabulary.Prepared).Location, place);
        Assert.Equal(isPlaceNamed, place is not null);
    }

    [Fact]
    public void Suggestions_go_on_without_a_place_that_cannot_be_read()
    {
        var reader = new QueryReader(new SearchQueryOptions(), new SearchMetrics(metrics.Factory), logger)
        {
            FindPlace = (raw, _, _) => throw new InvalidOperationException($"cannot read {raw}")
        };

        Assert.Null(reader.PlaceIn("near whitefield 9876543210", TestVocabulary.Prepared));

        Assert.Equal(1, metrics.Sum(SearchMetrics.InterpretationFailures));
        var entry = Assert.Single(logger.Entries);
        Assert.Equal((LogLevel.Error, false), (entry.Level, entry.HasException));
        Assert.Contains("System.InvalidOperationException", entry.Message);
        Assert.DoesNotContain("9876543210", entry.Message);
    }

    [Theory]
    [InlineData("plumber near whitefield", "plumber whitefield")]
    [InlineData("ನಲ್ಲಿ ರಿಪೇರಿ ಹತ್ತಿರ", "ನಲ್ಲಿ ರಿಪೇರಿ")]
    [InlineData("fan fan", "fan")]
    [InlineData("?!", "")]
    public void Plain_words_are_letters_digits_and_vowel_signs_without_place_markers(string raw, string expected) =>
        Assert.Equal(expected, QueryReader.PlainWordsOf(raw).Normalized);

    [Fact]
    public void Characters_the_database_refuses_never_reach_a_plain_word()
    {
        const char zeroWidthJoiner = (char)0x200D;
        const char halfAnEmoji = (char)0xD83D;
        var typed = $"{(char)0}tap{zeroWidthJoiner} {char.ConvertFromUtf32(0x1F600)} repair {halfAnEmoji}";

        Assert.Equal("tap repair", QueryReader.PlainWordsOf(typed).Normalized);
    }

    private QueryReader FailingReader() =>
        new(new SearchQueryOptions(), new SearchMetrics(metrics.Factory), logger)
        {
            Interpret = (raw, _, _, _) => throw new InvalidOperationException($"cannot read {raw}")
        };
}
