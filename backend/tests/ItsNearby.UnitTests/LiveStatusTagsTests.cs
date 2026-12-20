using ItsNearby.Modules.Provider;

namespace ItsNearby.UnitTests;

/// <summary>ST-054 design §9.2 item 2: the live-status tag and API-40.12's optional If-Match.</summary>
public sealed class LiveStatusTagsTests
{
    [Fact]
    public void A_status_is_tagged_by_the_moment_it_was_set_and_none_by_a_fixed_tag()
    {
        var setAt = new DateTime(2026, 12, 20, 9, 30, 0, DateTimeKind.Utc).AddTicks(10);

        Assert.Equal($"s{setAt.Ticks}", LiveStatusTags.Of(setAt));
        Assert.NotEqual(LiveStatusTags.Of(setAt), LiveStatusTags.Of(setAt.AddTicks(10)));
        Assert.Equal("none", LiveStatusTags.Of(null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void No_if_match_is_no_precondition(string? ifMatch)
    {
        var parsed = LiveStatusTags.Parse(ifMatch);

        Assert.True(parsed.IsSuccess);
        Assert.Null(parsed.Value.ExpectedTag);
    }

    [Theory]
    [InlineData("\"none\"", "none")]
    [InlineData("\"s639000000000000010\"", "s639000000000000010")]
    public void One_tag_in_quotes_is_the_precondition(string ifMatch, string tag) =>
        Assert.Equal(tag, LiveStatusTags.Parse(ifMatch).Value!.ExpectedTag);

    [Theory]
    [InlineData("none")]
    [InlineData("\"")]
    [InlineData("\"\"")]
    [InlineData("\"s\"")]
    [InlineData("\"s-1\"")]
    [InlineData("\"s1 \"")]
    [InlineData("\"S1\"")]
    [InlineData("\"s١\"")]
    [InlineData("\"nonе\"")]
    [InlineData("W/\"none\"")]
    [InlineData("*")]
    [InlineData("\"none\",\"s1\"")]
    [InlineData("\"none")]
    [InlineData("none\"")]
    public void Anything_else_is_refused_not_read_as_no_precondition(string ifMatch)
    {
        var parsed = LiveStatusTags.Parse(ifMatch);

        Assert.False(parsed.IsSuccess);
        Assert.Equal((400, "validation_failed"), (parsed.Error.Status, parsed.Error.Code));
    }
}
