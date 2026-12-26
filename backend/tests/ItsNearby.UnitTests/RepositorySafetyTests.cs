using System.Text.RegularExpressions;

namespace ItsNearby.UnitTests;

/// <summary>
/// ARC-08.2 (security scan 2026-12-26): what keeps a secret out of the repository and the local stack off the
/// network, checked where a later edit would quietly undo it.
/// </summary>
public sealed partial class RepositorySafetyTests
{
    [Fact]
    public void Every_port_the_local_stack_publishes_is_bound_to_loopback()
    {
        // The compose file's passwords are public and its API serves /dev/otp-inbox.
        var compose = File.ReadAllText(Path.Combine(RepositoryRoot(), "infra", "docker-compose.yml"));

        var published = PublishedPortRegex().Matches(compose).Select(match => match.Groups[1].Value).ToList();

        Assert.True(published.Count >= 10, "The pattern no longer finds the compose file's ports.");
        Assert.All(published, port => Assert.StartsWith("127.0.0.1:", port, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(".env.*")]
    [InlineData("!.env.example")]
    [InlineData("*.local.json")]
    [InlineData("appsettings.Production.json")]
    [InlineData("appsettings.Staging.json")]
    [InlineData("*.tfvars")]
    [InlineData("*.tfvars.json")]
    [InlineData("*.tfstate")]
    [InlineData("*.pem")]
    [InlineData("*.key")]
    [InlineData("*.p12")]
    [InlineData("*.pfx")]
    [InlineData("*.jks")]
    [InlineData("*.keystore")]
    [InlineData("key.properties")]
    [InlineData("google-services.json")]
    [InlineData("GoogleService-Info.plist")]
    [InlineData("*.mmdb")]
    public void A_file_that_holds_a_secret_is_ignored_by_git(string pattern)
    {
        var ignored = File.ReadAllLines(Path.Combine(RepositoryRoot(), ".gitignore")).Select(line => line.Trim());

        Assert.Contains(pattern, ignored);
    }

    // A port entry of a `ports: [...]` list: "5432:5432" or "127.0.0.1:5432:5432".
    [GeneratedRegex("""(?<=ports:\s*\[[^\]]*)"([0-9.:]+)"(?=[^\]]*\])""")]
    private static partial Regex PublishedPortRegex();

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(directory.FullName, "infra", "db", "migrations")))
            directory = directory.Parent!;
        return directory.FullName;
    }
}
