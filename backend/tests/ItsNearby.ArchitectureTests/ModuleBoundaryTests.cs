using System.Reflection;
using System.Text.RegularExpressions;
using ItsNearby.Api;
using NetArchTest.Rules;

namespace ItsNearby.ArchitectureTests;

/// <summary>
/// ARC-02.1: a module may reference other modules only through their *.Contracts assemblies.
/// ARC-02.3: and read their tables only through their v_public_* views.
/// SRCH-04.1 / D010: search must never depend on entitlements or billing.
/// </summary>
public class ModuleBoundaryTests
{
    private static readonly string[] ModuleNames = ModuleCatalog.All
        .Select(m => m.GetType().Namespace!.Split('.').Last())
        .ToArray();

    public static TheoryData<string> Modules()
    {
        var data = new TheoryData<string>();
        foreach (var m in ModuleNames) data.Add(m);
        return data;
    }

    [Theory]
    [MemberData(nameof(Modules))]
    public void Module_does_not_depend_on_other_module_implementations(string module)
    {
        // By assembly, not namespace: NetArchTest's HaveDependencyOn matches namespace prefixes, so it would also
        // refuse the *.Contracts a module may use (ST-030: Search consumes Taxonomy's TaxonomyChanged).
        var referencedAssemblies = AssemblyOf(module).GetReferencedAssemblies().Select(name => name.Name!);
        var otherImplementations = ModuleNames.Where(name => name != module)
            .Select(name => $"ItsNearby.Modules.{name}");

        Assert.Empty(referencedAssemblies.Intersect(otherImplementations));
    }

    /// <summary>
    /// ARC-02.3: a module's SQL names another module's schema only through that module's <c>v_public_*</c> views.
    /// The one exception is <c>admin.audit_events</c>, which every module writes in its own transaction (ARC-05.1).
    /// </summary>
    [Theory]
    [MemberData(nameof(Modules))]
    public void Module_sql_uses_other_schemas_only_through_their_public_views(string module)
    {
        var ownSchema = ModuleCatalog.All.Single(m => m.GetType().Assembly == AssemblyOf(module)).Schema;
        var otherSchemas = ModuleCatalog.All.Select(m => m.Schema).Where(schema => schema != ownSchema);
        // SQL names are lower snake_case, which keeps out C# members such as provider.GetRequiredService.
        var qualifiedName = new Regex($@"\b(?:{string.Join('|', otherSchemas)})\.[a-z_][a-z0-9_]*\b");

        var crossModuleNames = Directory
            .EnumerateFiles(SourceDirectoryOf(module), "*.cs", SearchOption.AllDirectories)
            .Where(path => !IsBuildOutput(path))
            .SelectMany(path => qualifiedName.Matches(File.ReadAllText(path)).Select(match => match.Value))
            .Where(name => !name.Split('.')[1].StartsWith("v_public_", StringComparison.Ordinal)
                && name != "admin.audit_events")
            .Distinct();

        Assert.Empty(crossModuleNames);
    }

    [Fact]
    public void Search_never_depends_on_entitlements_or_billing()
    {
        var search = ModuleCatalog.All.Single(m => m.Schema == "search").GetType().Assembly;
        var result = Types.InAssembly(search)
            .ShouldNot().HaveDependencyOnAny("ItsNearby.Modules.Entitlements", "ItsNearby.Modules.Billing")
            .GetResult();
        Assert.True(result.IsSuccessful);
    }

    [Fact]
    public void Every_module_owns_a_distinct_schema()
    {
        var schemas = ModuleCatalog.All.Select(m => m.Schema).ToList();
        Assert.Equal(schemas.Count, schemas.Distinct().Count());
    }

    private static Assembly AssemblyOf(string module) =>
        ModuleCatalog.All.Single(m => m.GetType().Namespace!.EndsWith($".{module}")).GetType().Assembly;

    private static string SourceDirectoryOf(string module)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(directory.FullName, "src", "Modules")))
            directory = directory.Parent ?? throw new DirectoryNotFoundException("backend/src/Modules not found.");
        return Path.Combine(directory.FullName, "src", "Modules", module, $"ItsNearby.Modules.{module}");
    }

    private static bool IsBuildOutput(string path) =>
        path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) is var parts
        && (parts.Contains("bin") || parts.Contains("obj"));
}
