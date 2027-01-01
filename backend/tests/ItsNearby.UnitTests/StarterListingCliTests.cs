using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.UnitTests;

/// <summary>ST-083 design §9.2: the command line of <c>starter-listings</c> and its exit codes.</summary>
public sealed class StarterListingCliTests
{
    [Fact]
    public void A_read_names_its_file_and_perhaps_the_hash_it_confirms()
    {
        var preview = StarterReadCommand.Parse(["starter-listings", "read", "places.json"]);
        var confirmed = StarterReadCommand.Parse(["starter-listings", "read", "places.json", "--confirm", "abc"]);

        Assert.Equal(("places.json", null), (preview!.File, preview.ConfirmedSha256));
        Assert.Equal(("places.json", "abc"), (confirmed!.File, confirmed.ConfirmedSha256));
        Assert.Equal("places.json.names.txt", preview.NamesFile);
    }

    [Theory]
    [InlineData("starter-listings")]
    [InlineData("starter-listings read")]
    [InlineData("starter-listings read ")]
    [InlineData("starter-listings show places.json")]
    [InlineData("starter-listings read places.json --confirm")]
    [InlineData("starter-listings read places.json --confirm ")]
    [InlineData("starter-listings read places.json --force abc")]
    [InlineData("starter-listings read places.json --confirm abc more")]
    [InlineData("staff-role read places.json")]
    public async Task Anything_else_prints_the_usage_and_exits_with_2(string line)
    {
        var output = new StringWriter();

        var code = await StarterListingCli.RunAsync(Services(), line.Split(' '), output, CancellationToken.None);

        Assert.Equal(2, code);
        Assert.Equal($"Usage: {StarterReadCommand.Usage}", output.ToString().Trim());
    }

    [Fact]
    public async Task A_file_that_is_refused_exits_with_1_and_says_why()
    {
        var output = new StringWriter();

        var code = await StarterListingCli.RunAsync(Services(), ["starter-listings", "read", "no-such-file.json"],
            output, CancellationToken.None);

        Assert.Equal((1, "There is no such file."), (code, output.ToString().Trim()));
    }

    [Fact]
    public async Task A_stopped_command_says_that_it_can_go_on()
    {
        var file = Path.GetTempFileName();
        try
        {
            var output = new StringWriter();
            using var stopped = new CancellationTokenSource();
            await stopped.CancelAsync();

            var code = await StarterListingCli.RunAsync(Services(), ["starter-listings", "read", file], output,
                stopped.Token);

            Assert.Equal(StarterListingCli.CancelledExitCode, code);
            Assert.StartsWith("Stopped.", output.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>The command without a database: nothing here gets that far.</summary>
    private static ServiceProvider Services()
    {
        var connections = new FakeConnections();
        return new ServiceCollection().AddSingleton(new StarterListingCommands(connections,
            new StarterTaxonomy(new NoTaxonomy(), new NoTaxonomy()), StarterTestKit.Keys(),
            new StarterListingWriter(connections, null!, null!, null!, null!))).BuildServiceProvider();
    }

    private sealed class NoTaxonomy : ISearchVocabularySource, ICategoryRuleSource
    {
        Task<SearchVocabulary> ISearchVocabularySource.GetAsync(CancellationToken ct) =>
            throw new NotSupportedException();

        Task<CategoryRuleBook> ICategoryRuleSource.GetAsync(CancellationToken ct) =>
            throw new NotSupportedException();
    }
}
