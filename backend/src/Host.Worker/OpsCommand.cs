using ItsNearby.Modules.Identity;
using ItsNearby.Modules.Provider;
using ItsNearby.Modules.Taxonomy;

namespace ItsNearby.Worker;

/// <summary>
/// A command that staff run on the server in the worker's image, which does one thing and exits: what it registers
/// beside the worker's own services, and how it runs. Its words aren't configuration.
/// </summary>
internal sealed record OpsCommand(
    Action<IServiceCollection, IConfiguration> Register,
    Func<IServiceProvider, IReadOnlyList<string>, TextWriter, CancellationToken, Task<int>> RunAsync)
{
    private static readonly Dictionary<string, OpsCommand> ByName = new(StringComparer.Ordinal)
    {
        // ST-091: the only one that needs the pepper, as it hashes enrolment codes.
        [StaffFactorCommand.Name] = new(IdentityModule.RegisterStaffFactorCommands, StaffFactorCli.RunAsync),
        // ST-052
        [StaffRoleCommand.Name] = new((services, _) => services.AddSingleton<StaffRoleCommands>(),
            StaffRoleCli.RunAsync),
        // ST-083: with Taxonomy's catalog, which the worker's jobs don't need.
        [StarterReadCommand.Name] = new((services, configuration) =>
        {
            TaxonomyModule.RegisterCatalog(services, configuration);
            ProviderModule.RegisterStarterListings(services, configuration);
        }, StarterListingCli.RunAsync)
    };

    /// <summary>The command that the first word names, or null: then the worker runs its jobs.</summary>
    public static OpsCommand? Find(IReadOnlyList<string> args) =>
        args.Count > 0 ? ByName.GetValueOrDefault(args[0]) : null;
}
