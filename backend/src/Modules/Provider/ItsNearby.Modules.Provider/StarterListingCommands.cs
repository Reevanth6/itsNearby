using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Taxonomy.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>A command's answer: done, or why nothing was done. The text names places by id, never by name.</summary>
public sealed record StarterCommandResult(bool IsDone, string Message);

/// <summary>What the rules need from Taxonomy.</summary>
public sealed record StarterTaxonomy(ISearchVocabularySource Vocabulary, ICategoryRuleSource Rules);

/// <summary>
/// ST-083 design §9.2: the operator's <c>starter-listings read</c>, run on the server as a command of the worker. It
/// says what a map file would change; with <c>--confirm</c> and that file's SHA-256 it stores it. Nobody sees a
/// starter listing while the switch is off.
/// </summary>
public sealed class StarterListingCommands(IDbConnectionFactory database, StarterTaxonomy taxonomy,
    StarterRemovalKeys removalKeys, StarterListingWriter writer)
{
    public async Task<StarterCommandResult> ReadAsync(StarterReadCommand command, CancellationToken ct)
    {
        try
        {
            var map = await StarterMapFile.ReadAsync(command.File, ct);
            if (command.ConfirmedSha256 is { } confirmed
                && !confirmed.Equals(map.Sha256, StringComparison.OrdinalIgnoreCase))
                return new(false, $"This isn't the file you looked at: its SHA-256 is {map.Sha256}.");
            return await OneAtATimeAsync(connection => ReadAsync(connection, map, command, ct), ct);
        }
        catch (StarterMapRefusedException refusal)
        {
            return new(false, refusal.Message);
        }
    }

    private async Task<StarterCommandResult> ReadAsync(NpgsqlConnection connection, StarterMap map,
        StarterReadCommand command, CancellationToken ct)
    {
        var steps = await PlanAsync(connection, map, ct);
        // The names stay out of the output, which a server keeps as a log.
        await File.WriteAllLinesAsync(command.NamesFile, StarterReadReport.NameLinesOf(steps), ct);
        var report = StarterReadReport.Of(map, steps, command.NamesFile);
        if (command.ConfirmedSha256 is null)
            return new(true, $"{report}\nNothing is stored. To store it: --confirm {map.Sha256}");

        var read = await writer.BeginAsync(map, steps, ct);
        var skipped = await writer.StoreAsync(read, steps, ct);
        return new(true, $"{report}\nStored as read {read.Id}."
                         + (skipped > 0 ? $" {skipped} left as they were: claimed or suspended meanwhile." : ""));
    }

    private async Task<IReadOnlyList<StarterStep>> PlanAsync(NpgsqlConnection connection, StarterMap map,
        CancellationToken ct)
    {
        var catalog = new StarterCatalog(await taxonomy.Vocabulary.GetAsync(ct), await taxonomy.Rules.GetAsync(ct));
        var removed = new StarterRemovedPlaces(await StarterListingStore.RemovalsAsync(connection, ct), removalKeys);
        var places = map.Places.Select(place => (place.Id, Verdict: StarterPlaceRules.Judge(place, catalog))).ToList();
        var points = places.Where(place => place.Verdict.Listing is not null)
            .Select(place => (place.Id, place.Verdict.Listing!.Lat, place.Verdict.Listing.Lon)).ToList();
        return StarterPlanner.Plan(new StarterPlanInput(places,
            await StarterListingStore.LocalitiesAsync(connection, points, ct),
            await StarterListingStore.RowsAsync(connection, ct), catalog, removed,
            await StarterListingStore.JoinedShopsAsync(connection, ct)));
    }

    /// <summary>
    /// A session lock on a connection that stays open for the whole run, since every batch commits on its own. Let go
    /// here, or by the database when the process ends.
    /// </summary>
    private async Task<StarterCommandResult> OneAtATimeAsync(
        Func<NpgsqlConnection, Task<StarterCommandResult>> runAsync, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var isOurs = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT pg_try_advisory_lock(@key)", new { key = ProviderLocks.StarterListings }, cancellationToken: ct));
        if (!isOurs) return new(false, "Another starter-listings command is running.");
        try
        {
            return await runAsync(connection);
        }
        finally
        {
            await connection.ExecuteAsync("SELECT pg_advisory_unlock(@key)",
                new { key = ProviderLocks.StarterListings });
        }
    }
}

/// <summary>One parsed <c>starter-listings read</c> command line.</summary>
public sealed record StarterReadCommand(string File, string? ConfirmedSha256)
{
    public const string Name = "starter-listings";
    public const string Usage = "starter-listings read <map file> [--confirm <its SHA-256>]";

    /// <summary>Beside the map file, to be deleted with it (security review ST-083 N-7).</summary>
    public string NamesFile => $"{File}.names.txt";

    /// <summary>The command in <paramref name="args"/> (after the program name), or null when it isn't one.</summary>
    public static StarterReadCommand? Parse(IReadOnlyList<string> args) => args switch
    {
        [Name, "read", { Length: > 0 } file] => new StarterReadCommand(file, null),
        [Name, "read", { Length: > 0 } file, "--confirm", { Length: > 0 } sha256] =>
            new StarterReadCommand(file, sha256),
        _ => null
    };
}

/// <summary>The worker's command line for <see cref="StarterListingCommands"/>: prints, gives the exit code.</summary>
public static class StarterListingCli
{
    /// <summary>As the other commands answer a Ctrl+C: 128 + SIGINT.</summary>
    public const int CancelledExitCode = 130;

    public static async Task<int> RunAsync(IServiceProvider services, IReadOnlyList<string> args, TextWriter output,
        CancellationToken ct)
    {
        if (StarterReadCommand.Parse(args) is not { } command)
        {
            await output.WriteLineAsync($"Usage: {StarterReadCommand.Usage}");
            return 2;
        }
        try
        {
            var result = await services.GetRequiredService<StarterListingCommands>().ReadAsync(command, ct);
            await output.WriteLineAsync(result.Message);
            return result.IsDone ? 0 : 1;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await output.WriteLineAsync("Stopped. What was stored stays; the same command goes on from there.");
            return CancelledExitCode;
        }
    }
}
