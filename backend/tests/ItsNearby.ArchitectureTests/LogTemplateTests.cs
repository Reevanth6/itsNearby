using System.Text.RegularExpressions;
using ItsNearby.Infrastructure.Telemetry;

namespace ItsNearby.ArchitectureTests;

/// <summary>
/// ST-082 slice 1 (design §11, security review S-2): code masks at the source, so no log template and no log scope
/// in <c>backend/src</c> names a phone, an email, a contact, an address, search text, a code or a secret, unless the
/// name says the value is masked (<c>{MaskedPhone}</c>). The redactor is the net under this rule, not a reason to drop
/// it.
/// </summary>
public sealed partial class LogTemplateTests
{
    [Fact]
    public void No_log_call_in_the_source_names_personal_data()
    {
        var sourceDirectory = Path.Combine(BackendDirectory(), "src");
        var offences = Directory.EnumerateFiles(sourceDirectory, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                           && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .SelectMany(path => ForbiddenNamesIn(File.ReadAllText(path))
                .Select(name => $"{Path.GetRelativePath(sourceDirectory, path)}: {name}"))
            .ToList();

        Assert.Empty(offences);
    }

    [Fact]
    public void The_scan_finds_names_in_templates_and_scope_keys_and_ignores_other_strings()
    {
        // The guard above passes on an empty scan, so the scan itself is checked against code that offends.
        const string code = """
            logger.LogWarning(exception, "Send to {Phone} failed, {Attempt}", phone,
                attempt);
            logger.LogInformation("Sent to {MaskedPhone} as {Email:l}", masked, email);
            using var scope = logger.BeginScope(new Dictionary<string, object> { ["addressLine1"] = line });
            var url = $"/v1/{code}";
            var route = "/v1/grievances/{ticketNumber}";
            """;

        Assert.Equal(["Phone", "Email", "addressLine1"], ForbiddenNamesIn(code));
    }

    private static List<string> ForbiddenNamesIn(string code) =>
        LogCallRegex().Matches(code)
            .SelectMany(call => StringLiteralRegex().Matches(call.Value).SelectMany(NamesIn))
            .Where(LogRedactor.IsForbiddenTemplateName).ToList();

    private static IEnumerable<string> NamesIn(Match literal)
    {
        var text = literal.Groups["text"].Value;
        return literal.Groups["key"].Success
            ? [text]
            : HoleRegex().Matches(text).Select(hole => hole.Groups["name"].Value);
    }

    private static string BackendDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ItsNearby.slnx")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("backend/ItsNearby.slnx not found.");
    }

    // A logging call or a scope, up to the end of its statement.
    [GeneratedRegex(
        @"\.(?:Log(?:Trace|Debug|Information|Warning|Error|Critical)?|BeginScope)"
        + @"\s*\((?:[^;""]|""(?:[^""\\]|\\.)*"")*;")]
    private static partial Regex LogCallRegex();

    // A string literal that isn't interpolated, as a template or as a ["key"] of a scope's dictionary.
    [GeneratedRegex(@"(?<!\$)(?:\[(?<key>"")(?<text>[^""]*)""\]|""(?<text>(?:[^""\\]|\\.)*)"")")]
    private static partial Regex StringLiteralRegex();

    [GeneratedRegex(@"(?<!\{)\{(?<name>[A-Za-z_][A-Za-z0-9_]*)(?:[,:][^}]*)?\}")]
    private static partial Regex HoleRegex();
}
