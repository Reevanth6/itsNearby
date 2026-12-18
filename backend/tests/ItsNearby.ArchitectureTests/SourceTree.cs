namespace ItsNearby.ArchitectureTests;

/// <summary>The backend's C# sources, for the rules a compiled assembly can't show (SQL in strings).</summary>
internal static class SourceTree
{
    /// <summary><c>backend/src</c>, found by walking up from the test's output directory.</summary>
    public static string SourceRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(directory.FullName, "src", "Modules")))
            directory = directory.Parent ?? throw new DirectoryNotFoundException("backend/src/Modules not found.");
        return Path.Combine(directory.FullName, "src");
    }

    /// <summary>Every <c>*.cs</c> file under <paramref name="directory"/>, build output left out.</summary>
    public static IEnumerable<string> CSharpFilesUnder(string directory) =>
        Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories).Where(path => !IsBuildOutput(path));

    private static bool IsBuildOutput(string path) =>
        path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) is var parts
        && (parts.Contains("bin") || parts.Contains("obj"));
}
