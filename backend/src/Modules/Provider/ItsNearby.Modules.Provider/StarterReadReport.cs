using System.Globalization;
using System.Text;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// What a read tells the operator: counts and ids, which a log may keep, and apart from them the names, for a file of
/// their own (ST-083 design §9.2; security review S-7, N-7).
/// </summary>
public static class StarterReadReport
{
    /// <summary>So many ids are listed for staff; the rest are counted.</summary>
    public const int MostListed = 20;

    public static string Of(StarterMap map, IReadOnlyList<StarterStep> steps, string namesFile)
    {
        var text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture,
            $"Map of {map.MapDate:yyyy-MM-dd}, {map.Places.Count} places, SHA-256 {map.Sha256}");
        text.AppendLine(CultureInfo.InvariantCulture,
            $"New: {Count(StarterAction.Add)}. Changed: {Count(StarterAction.Change)}. "
            + $"As they were: {Count(StarterAction.Keep)}. Claimed, not touched: {Count(StarterAction.LeaveAlone)}.");
        text.AppendLine($"Ended: {ByRule(StarterAction.End)}");
        text.AppendLine($"Left out: {ByRule(StarterAction.LeaveOut)}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Nothing kept of: {Count(StarterAction.Forget)}");
        text.AppendLine($"For staff, as they are claimed or suspended: {ForStaff()}");
        text.Append($"The new and changed names are in {namesFile}. Delete it with the map file.");
        return text.ToString();

        int Count(StarterAction action) => steps.Count(step => step.Action == action);

        string ByRule(StarterAction action)
        {
            var rules = steps.Where(step => step.Action == action).GroupBy(step => step.Rule!)
                .OrderByDescending(rule => rule.Count()).ThenBy(rule => rule.Key, StringComparer.Ordinal)
                .Select(rule => $"{rule.Key} {rule.Count()}").ToList();
            return rules.Count == 0 ? "none" : string.Join(", ", rules);
        }

        string ForStaff()
        {
            var waiting = steps.Where(step => step.Action == StarterAction.AskStaff)
                .Select(step => $"{step.Row!.Standing!.BusinessId} ({step.Rule})").ToList();
            if (waiting.Count == 0) return "none";
            var listed = string.Join(", ", waiting.Take(MostListed));
            return waiting.Count > MostListed ? $"{listed} and {waiting.Count - MostListed} more" : listed;
        }
    }

    public static IEnumerable<string> NameLinesOf(IEnumerable<StarterStep> steps) => steps.SelectMany(step =>
        step.Action switch
        {
            StarterAction.Add => [$"NEW\t{step.Id}\t{NamesOf(step.Listing!)}"],
            StarterAction.Change when NamesOf(step.Row!.Standing!.Listing) != NamesOf(step.Listing!) =>
                [$"CHANGED\t{step.Id}\t{NamesOf(step.Row.Standing.Listing)}\t{NamesOf(step.Listing!)}"],
            _ => Array.Empty<string>()
        });

    private static string NamesOf(StarterListing listing) =>
        listing.NameKn is null ? listing.Name : $"{listing.Name} / {listing.NameKn}";
}
