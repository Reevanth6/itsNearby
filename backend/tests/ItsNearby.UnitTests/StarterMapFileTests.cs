using System.Security.Cryptography;
using System.Text;
using ItsNearby.Modules.Provider;

namespace ItsNearby.UnitTests;

/// <summary>ST-083 design §9.2 (security review S-6): a map file is read whole and checked, or refused.</summary>
public sealed class StarterMapFileTests
{
    private const string Node = """
        {"type":"node","id":7,"lat":12.9,"lon":77.6,"timestamp":"2025-06-01T10:00:00Z","user":"somebody",
         "tags":{"shop":"bakery","name":"Asha Bakery"}}
        """;

    [Fact]
    public void A_file_gives_its_hash_the_map_s_date_and_its_places_in_the_order_of_ids()
    {
        var content = File($$"""
            {"type":"way","id":3,"center":{"lat":12.8,"lon":77.5},"timestamp":"2025-06-01T15:30:00+05:30","tags":{} },
            {{Node}}
            """);

        var map = StarterMapFile.Parse(content);

        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(content)), map.Sha256);
        Assert.Equal(new DateTimeOffset(2027, 1, 1, 5, 31, 37, TimeSpan.Zero), map.MapDate);
        Assert.Equal(["node/7", "way/3"], map.Places.Select(place => place.Id.ToString()));
        Assert.Equal((12.9, 77.6), (map.Places[0].Lat, map.Places[0].Lon));
        Assert.Equal((12.8, 77.5), (map.Places[1].Lat, map.Places[1].Lon)); // a building has its middle
        Assert.Equal(new DateTimeOffset(2025, 6, 1, 10, 0, 0, TimeSpan.Zero), map.Places[1].EditedAt);
        Assert.Equal(TimeSpan.Zero, map.Places[1].EditedAt.Offset); // the database takes no other offset
        Assert.Equal("Asha Bakery", map.Places[0].Tags["name"]);
    }

    [Theory]
    [InlineData("{", "isn't the JSON we expect, near line 1")]
    [InlineData("[]", "how old its map is")]
    [InlineData("{}", "how old its map is")]
    [InlineData("""{"osm3s":1}""", "how old its map is")]
    [InlineData("""{"osm3s":{"timestamp_osm_base":"yesterday"}}""", "how old its map is")]
    [InlineData("""{"osm3s":{"timestamp_osm_base":"2027-01-01T00:00:00Z"}}""", "no list of places")]
    [InlineData("""{"osm3s":{"timestamp_osm_base":"2027-01-01T00:00:00Z"},"elements":{}}""", "no list of places")]
    [InlineData("""{"osm3s":{"timestamp_osm_base":"2027-01-01T00:00:00Z"},"elements":[],"remark":"timed out"}""",
        "isn't whole (remark)")]
    [InlineData("""{"osm3s":{"timestamp_osm_base":"2027-01-01T00:00:00Z"},"elements":[],"elements":[]}""",
        "isn't the JSON we expect")]
    public void A_file_of_another_shape_is_refused(string content, string why) =>
        Assert.Contains(why, RefusalOf(Encoding.UTF8.GetBytes(content)));

    [Theory]
    [InlineData("1", "has no id")]
    [InlineData("""{"id":7}""", "has no id")]
    [InlineData("""{"type":7,"id":7}""", "has no id")]
    [InlineData("""{"type":"shop","id":7}""", "has no id")]
    [InlineData("""{"type":"node"}""", "has no id")]
    [InlineData("""{"type":"node","id":"7"}""", "has no id")]
    [InlineData("""{"type":"node","id":7.5}""", "has no id")]
    [InlineData("""{"type":"node","id":0}""", "has no id")]
    [InlineData("""{"type":"node","id":7}""", "node/7 has no point")]
    [InlineData("""{"type":"node","id":7,"lat":12.9}""", "node/7 has no point")]
    [InlineData("""{"type":"node","id":7,"lat":"12.9","lon":77.6}""", "node/7 has no point")]
    [InlineData("""{"type":"node","id":7,"lat":90.1,"lon":77.6}""", "node/7 has no point")]
    [InlineData("""{"type":"node","id":7,"lat":-90.1,"lon":77.6}""", "node/7 has no point")]
    [InlineData("""{"type":"node","id":7,"lat":1e400,"lon":77.6}""", "node/7 has no point")]
    [InlineData("""{"type":"node","id":7,"lat":12.9,"lon":-180.1}""", "node/7 has no point")]
    [InlineData("""{"type":"node","id":7,"lat":12.9,"lon":180.1}""", "node/7 has no point")]
    [InlineData("""{"type":"way","id":7,"center":5,"lat":12.9,"lon":77.6}""", "way/7 has no point")]
    [InlineData("""{"type":"node","id":7,"lat":12.9,"lon":77.6}""", "node/7 doesn't say when")]
    [InlineData("""{"type":"node","id":7,"lat":12.9,"lon":77.6,"timestamp":5}""", "node/7 doesn't say when")]
    [InlineData("""{"type":"node","id":7,"lat":12.9,"lon":77.6,"timestamp":"2025-06-01T10:00:00Z"}""",
        "node/7 has no tags")]
    [InlineData("""{"type":"node","id":7,"lat":12.9,"lon":77.6,"timestamp":"2025-06-01T10:00:00Z","tags":[]}""",
        "node/7 has no tags")]
    [InlineData(
        """{"type":"node","id":7,"lat":12.9,"lon":77.6,"timestamp":"2025-06-01T10:00:00Z","tags":{"name":5}}""",
        "node/7 has a tag")]
    [InlineData(
        """{"type":"node","id":7,"lat":12.9,"lon":77.6,"timestamp":"2025-06-01T10:00:00Z","tags":{"a":{"b":{}}}}""",
        "node/7 has a tag")]
    [InlineData(
        """{"type":"node","id":7,"lat":12.9,"lon":77.6,"timestamp":"2025-06-01T10:00:00Z","tags":{"name":"\ud800"}}""",
        "isn't valid Unicode")]
    [InlineData( // no characters: the first one would stop the read halfway, when a name is normalised
        """{"type":"node","id":7,"lat":12.9,"lon":77.6,"timestamp":"2025-06-01T10:00:00Z","tags":{"name":"a\ufffe"}}""",
        "node/7 has a tag")]
    [InlineData(
        """{"type":"node","id":7,"lat":12.9,"lon":77.6,"timestamp":"2025-06-01T10:00:00Z","tags":{"\uffff":"a"}}""",
        "node/7 has a tag")]
    public void One_bad_place_refuses_the_file(string element, string why) =>
        Assert.Contains(why, RefusalOf(File($"{Node},{element}")));

    [Fact]
    public void A_text_that_isn_t_UTF_8_refuses_the_file()
    {
        var content = File(Node);
        content[content.AsSpan().IndexOf("Asha"u8)] = 0xFF;

        Assert.Contains("isn't valid Unicode", RefusalOf(content));
    }

    [Fact]
    public void A_place_that_is_there_twice_refuses_the_file() =>
        Assert.Equal("node/7 is in the file twice.", RefusalOf(File($"{Node},{Node}")));

    [Fact]
    public void Tags_and_texts_have_a_limit_and_the_refusal_never_quotes_them()
    {
        var most = string.Join(',', Enumerable.Range(1, StarterMapFile.MaximumTags).Select(n => $"\"k{n}\":\"v\""));
        var longest = new string('a', StarterMapFile.MaximumTextLength);

        Assert.Equal(StarterMapFile.MaximumTags, StarterMapFile.Parse(File(Tagged(most))).Places[0].Tags.Count);
        Assert.Equal(longest, StarterMapFile.Parse(File(Tagged($"\"name\":\"{longest}\""))).Places[0].Tags["name"]);
        Assert.Contains("over 200 tags", RefusalOf(File(Tagged($"{most},\"one\":\"more\""))));
        Assert.Equal("node/7 has a tag that isn't a text of at most 300 characters.",
            RefusalOf(File(Tagged($"\"name\":\"{longest}a\""))));
        Assert.Contains("node/7 has a tag", RefusalOf(File(Tagged($"\"{longest}a\":\"name\""))));
    }

    [Fact]
    public void A_file_with_too_many_places_is_refused()
    {
        // Refused by its length: the places aren't looked at, so these needn't be any.
        var many = string.Join(',', Enumerable.Repeat("1", StarterMapFile.MaximumPlaces + 1));

        Assert.Equal("The file has over 100000 places.", RefusalOf(File(many)));
    }

    [Fact]
    public async Task A_file_that_isn_t_there_or_is_too_large_is_refused_before_it_is_read()
    {
        var folder = Directory.CreateTempSubdirectory("starter-map-");
        try
        {
            var path = Path.Combine(folder.FullName, "places.json");
            var missing = await Assert.ThrowsAsync<StarterMapRefusedException>(
                () => StarterMapFile.ReadAsync(path, CancellationToken.None));
            await using (var large = System.IO.File.Create(path)) large.SetLength(StarterMapFile.MaximumBytes + 1L);
            var tooLarge = await Assert.ThrowsAsync<StarterMapRefusedException>(
                () => StarterMapFile.ReadAsync(path, CancellationToken.None));
            await System.IO.File.WriteAllBytesAsync(path, File(Node));
            var read = await StarterMapFile.ReadAsync(path, CancellationToken.None);

            Assert.Equal("There is no such file.", missing.Message);
            Assert.Equal("The file is over 64 MB.", tooLarge.Message);
            Assert.Single(read.Places);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static string Tagged(string tags) => $$"""
        {"type":"node","id":7,"lat":12.9,"lon":77.6,"timestamp":"2025-06-01T10:00:00Z","tags":{ {{tags}} } }
        """;

    private static byte[] File(string elements) => Encoding.UTF8.GetBytes($$"""
        {"version":0.6,"osm3s":{"timestamp_osm_base":"2027-01-01T05:31:37Z"},"elements":[{{elements}}]}
        """);

    private static string RefusalOf(byte[] content) =>
        Assert.Throws<StarterMapRefusedException>(() => StarterMapFile.Parse(content)).Message;
}
