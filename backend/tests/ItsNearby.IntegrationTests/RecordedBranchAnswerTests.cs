using System.Text.Json.Nodes;
using static ItsNearby.IntegrationTests.ProfileSeed;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// BUG-047, BUG-066: the guest's answers of API-21.1 that the app's and the web's tests read too
/// (tests/fixtures/public-branch-answers.json), so neither client is tested against words the API never sends. A
/// change to the answer fails here until the recording follows it, and then fails a client that can't read it.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class RecordedBranchAnswerTests(PostgresFixture database) : IAsyncLifetime
{
    private const string RecordingFile = "public-branch-answers.json";

    public Task InitializeAsync() => WriteAsync(database.DataSource);

    public Task DisposeAsync() => DeleteAsync(database.DataSource);

    [Theory]
    [InlineData("storefront", Storefront)]
    [InlineData("serviceArea", ServiceAreaOnly)]
    [InlineData("temporarilyClosed", BranchOfClosed)]
    public async Task The_clients_tests_read_what_the_api_answers(string name, string branchId)
    {
        await using var factory = CreateFactory(database);
        var recording = JsonNode.Parse(
            await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, RecordingFile)))!;

        var answer = JsonNode.Parse(await factory.CreateClient().GetStringAsync($"/v1/branches/{branchId}"));

        Assert.True(JsonNode.DeepEquals(recording["answers"]![name], answer),
            $"tests/fixtures/{RecordingFile} no longer says what the API answers. Record \"{name}\" again: {answer}");
    }
}
