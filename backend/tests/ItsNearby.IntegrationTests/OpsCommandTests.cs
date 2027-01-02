using ItsNearby.Modules.Identity;
using ItsNearby.Modules.Provider;
using ItsNearby.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// Which command the worker's first word names, and that each brings its own services. That the real worker can make
/// them is <see cref="WorkerOpsCommandTests"/>'s.
/// </summary>
public sealed class OpsCommandTests
{
    [Theory]
    [InlineData("staff-factor", typeof(StaffFactorCommands))]
    [InlineData("staff-role", typeof(StaffRoleCommands))]
    [InlineData("starter-listings", typeof(StarterListingCommands))]
    public void The_first_word_names_the_command_and_its_services(string name, Type service)
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Security:OtpPepper"] = DatabaseApiFactory.TestOtpPepper }).Build();

        OpsCommand.Find([name, "anything"])!.Register(services, configuration);

        Assert.Single(services, registered => registered.ServiceType == service);
    }

    [Theory]
    [InlineData("staff-factor")]
    [InlineData("staff-role")]
    [InlineData("starter-listings")]
    public async Task A_command_without_its_words_says_how_to_use_it(string name)
    {
        // Each answers with its own usage, so no two are swapped. It needs no service to say so.
        var output = new StringWriter();
        await using var services = new ServiceCollection().BuildServiceProvider();

        var exitCode = await OpsCommand.Find([name])!.RunAsync(services, [name], output, CancellationToken.None);

        Assert.Equal(2, exitCode);
        Assert.StartsWith($"Usage: {name} ", output.ToString());
    }

    [Theory]
    [InlineData]
    [InlineData("--environment", "Development")]
    [InlineData("starter")]
    public void Anything_else_runs_the_jobs(params string[] args) => Assert.Null(OpsCommand.Find(args));
}
