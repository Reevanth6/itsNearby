using System.Text.Json.Nodes;
using Dapper;
using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Engagement;

/// <summary>
/// Engagement's part of a person's file (ID-05.3; ST-115 design §4): their recent searches, as the search page lists
/// them, and whether new ones are recorded.
/// </summary>
public sealed class SearchesDataPart : IPersonalDataPart
{
    public string Section => "searches";

    public async Task<object> ReadAsync(PersonalDataReader reader, CancellationToken ct)
    {
        var person = new { reader.UserId };
        // No row: the person never turned it off (SearchHistoryStore).
        var isRecording = await reader.Connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT coalesce((SELECT is_recording_enabled FROM engagement.search_history_settings
                             WHERE user_id = @UserId), true)
            """, person, reader.Transaction, cancellationToken: ct));
        var searches = await reader.ListAsync<SearchRow>("searches.recent", """
            SELECT history.query_text AS query, history.locale, locality.name_en AS area,
                   history.filters::text AS filters, history.searched_at AS searchedAt
            FROM engagement.search_history history
            LEFT JOIN taxonomy.v_public_localities locality ON locality.locality_id = history.locality_id
            WHERE history.user_id = @UserId ORDER BY history.searched_at DESC, history.id DESC
            """, person, ct);
        return new SearchesSection(isRecording, searches.Select(search => new SearchInFile(search.Query,
            search.Locale, search.Area, search.Filters is { } filters ? JsonNode.Parse(filters) : null,
            search.SearchedAt)).ToList());
    }

    private sealed record SearchesSection(bool IsRecordingEnabled, IReadOnlyList<SearchInFile> Recent);

    private sealed record SearchInFile(string Query, string? Locale, string? Area, JsonNode? Filters,
        DateTime SearchedAt);

    private sealed record SearchRow(string Query, string? Locale, string? Area, string? Filters, DateTime SearchedAt);
}
