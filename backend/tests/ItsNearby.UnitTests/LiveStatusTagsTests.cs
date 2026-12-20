using ItsNearby.Modules.Provider;

namespace ItsNearby.UnitTests;

/// <summary>ST-054 design §9.2 item 2: the live-status tag and API-40.12's optional If-Match.</summary>
public sealed class LiveStatusTagsTests
{
    private static readonly Guid Branch = Guid.Parse("00000000-0000-0000-0000-0000000000b1");

    private static readonly DateTime SetAt = new DateTime(2026, 12, 20, 9, 30, 0, DateTimeKind.Utc).AddTicks(10);

    [Fact]
    public void A_status_is_tagged_by_its_branch_and_moment_and_none_by_a_fixed_tag()
    {
        var tag = LiveStatusTags.Of(Branch, SetAt);

        Assert.Equal(tag, LiveStatusTags.Of(Branch, SetAt));
        Assert.NotEqual(tag, LiveStatusTags.Of(Branch, SetAt.AddTicks(10)));
        Assert.NotEqual(tag, LiveStatusTags.Of(Guid.Parse("00000000-0000-0000-0000-0000000000b2"), SetAt));
        Assert.Equal("none", LiveStatusTags.Of(Branch, null));
    }

    [Fact]
    public void The_tag_does_not_show_when_the_status_was_set()
    {
        // Security S-11: the tag reaches a CATALOG_EDITOR and listings D037 hides, so it carries no readable time.
        var tag = LiveStatusTags.Of(Branch, SetAt);

        // The first 12 bytes of SHA-256 over the branch id's bytes and the ticks big-endian, as base64url after "s".
        var hashed = Branch.ToByteArray().Concat(BitConverter.GetBytes(SetAt.Ticks).Reverse()).ToArray();
        var expected = "s" + Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(hashed), 0, 12)
            .Replace('+', '-').Replace('/', '_');
        Assert.Equal(expected, tag);
        Assert.Matches("^s[A-Za-z0-9_-]{16}$", tag);
        Assert.DoesNotContain(SetAt.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture), tag);
        Assert.Equal(tag, LiveStatusTags.Parse($"\"{tag}\"").Value!.ExpectedTag);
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
    [InlineData("\"sAZaz09-_AZaz09-_\"", "sAZaz09-_AZaz09-_")]
    public void One_tag_in_quotes_is_the_precondition(string ifMatch, string tag) =>
        Assert.Equal(tag, LiveStatusTags.Parse(ifMatch).Value!.ExpectedTag);

    [Theory]
    [InlineData("none")]
    [InlineData("\"")]
    [InlineData("\"\"")]
    [InlineData("\"s\"")]
    [InlineData("\"s639000000000000010\"")]
    [InlineData("\"sAZaz09-_AZaz09-\"")]
    [InlineData("\"sAZaz09-_AZaz09-_A\"")]
    [InlineData("\"sAZaz09-_AZaz09+/\"")]
    [InlineData("\"sAZaz09-_AZaz09- \"")]
    [InlineData("\"SAZaz09-_AZaz09-_\"")]
    [InlineData("\"sAZaz09-_AZaz09-١\"")]
    [InlineData("\"sAZaz09-_AZaz09-е\"")]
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
