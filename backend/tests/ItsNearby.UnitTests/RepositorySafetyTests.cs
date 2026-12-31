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

        Assert.True(published.Count >= 11, "The pattern no longer finds the compose file's ports.");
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

    [Theory]
    [InlineData("Host.Api")]
    [InlineData("Host.Worker")]
    public void The_settings_every_environment_loads_name_no_database(string host)
    {
        // Security scan 2026-12-26: a host that forgot its connection string stops at start, rather than trying
        // the local stack's public password. The Development file holds the local one.
        var folder = Path.Combine(RepositoryRoot(), "backend", "src", host);
        var shared = File.ReadAllText(Path.Combine(folder, "appsettings.json"));
        var development = File.ReadAllText(Path.Combine(folder, "appsettings.Development.json"));

        Assert.DoesNotContain("ConnectionStrings", shared, StringComparison.Ordinal);
        Assert.DoesNotContain("Password", shared, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"Postgres\": \"Host=localhost;", development, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(".git")]
    [InlineData("web")]
    [InlineData("mobile")]
    [InlineData("**/bin")]
    [InlineData("**/.env")]
    [InlineData("**/.env.*")]
    [InlineData("**/*.local.json")]
    [InlineData("**/appsettings.Production.json")]
    [InlineData("**/*.pem")]
    public void An_image_build_is_sent_no_local_secret_and_nothing_it_does_not_copy(string pattern)
    {
        // The build context is the repository root: without this file a developer's own secret files and the whole
        // history reach the daemon, and what backend/ holds locally reaches a layer.
        var ignored = File.ReadAllLines(Path.Combine(RepositoryRoot(), ".dockerignore")).Select(line => line.Trim());

        Assert.Contains(pattern, ignored);
    }

    [Fact]
    public void An_image_build_is_still_sent_the_migrations()
    {
        // The API image copies infra/db/migrations: the folder is let back in after infra's other folders go, in
        // this order, and a broader line (plain "infra") would break the build.
        var lines = File.ReadAllLines(Path.Combine(RepositoryRoot(), ".dockerignore")).Select(line => line.Trim())
            .Where(line => line.Contains("infra", StringComparison.Ordinal) && !line.StartsWith('#')).ToList();

        Assert.Equal(["infra/*", "!infra/db", "infra/db/*", "!infra/db/migrations"], lines);
    }

    // Any entry of a `ports: [...]` list: "5432:5432", "127.0.0.1:5432:5432" or "127.0.0.1:${NAME:-5432}:5432".
    [GeneratedRegex("""(?<=ports:\s*\[[^\]]*)"([^"]+)"(?=[^\]]*\])""")]
    private static partial Regex PublishedPortRegex();

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(directory.FullName, "infra", "db", "migrations")))
            directory = directory.Parent!;
        return directory.FullName;
    }
}
