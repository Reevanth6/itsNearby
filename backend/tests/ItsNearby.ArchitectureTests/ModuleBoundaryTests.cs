using ItsNearby.Api;
using NetArchTest.Rules;

namespace ItsNearby.ArchitectureTests;

/// <summary>
/// ARC-02.1: a module may reference other modules only through their *.Contracts assemblies.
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
        var assembly = ModuleCatalog.All.Single(m => m.GetType().Namespace!.EndsWith($".{module}")).GetType().Assembly;
        var forbidden = ModuleNames.Where(n => n != module).Select(n => $"ItsNearby.Modules.{n}").ToArray();

        foreach (var ns in forbidden)
        {
            var result = Types.InAssembly(assembly)
                .ShouldNot().HaveDependencyOn(ns)
                .GetResult();
            // HaveDependencyOn matches by namespace prefix, so *.Contracts would also match;
            // contracts usage is checked separately once modules start using them.
            Assert.True(result.IsSuccessful,
                $"{module} must not depend on {ns}: {string.Join(", ", result.FailingTypeNames ?? [])}");
        }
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
}
