using System.Text.Json;
using Dapper;
using ItsNearby.Modules.Search.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Modules.Search;

/// <summary>
/// 03 §3.13 <c>search.query_interpretations</c>: a sample (<see cref="SearchOptions.InterpretationSampleRate"/>, at
/// most 5 %) of first pages, with what the query was understood as and how many results of each kind it found, for
/// search-relevance's tuning (ST-034). No user, session, device or origin is kept, nor a search that holds a phone
/// number, an email address or a UPI ID (<see cref="PersonalDetails"/>); rows go after 30 days
/// (<see cref="SearchRetentionCleanup"/>). Writing is best effort (<see cref="BestEffortWriter"/>): a sample is for
/// tuning only.
/// </summary>
internal sealed class QueryInterpretationLog(
    BestEffortWriter writer, IIdGenerator ids, SearchOptions options, ILogger<QueryInterpretationLog> logger)
{
    private static readonly JsonSerializerOptions RowJson = new(JsonSerializerDefaults.Web);

    /// <summary>A number from 0 (inclusive) to 1 (exclusive); a sample is kept below the rate. Tests fix it.</summary>
    internal Func<double> NextSample { private get; init; } = Random.Shared.NextDouble;

    public async Task MaybeRecordAsync(QueryInterpretation interpretation, IReadOnlyList<RankedResult> results,
        int radiusKm, CancellationToken ct)
    {
        if (NextSample() >= options.InterpretationSampleRate) return;
        // Left out whole, not masked: its keywords and model keys would still hold the number in pieces.
        if (PersonalDetails.HasAddress(interpretation.Raw) || PersonalDetails.HasLongNumber(interpretation.Raw)) return;
        var sample = new
        {
            id = ids.NewId(),
            rawQuery = interpretation.Raw,
            normalized = interpretation.Normalized,
            detectedLocale = interpretation.DetectedLocale,
            interpreted = JsonSerializer.Serialize(InterpretedOf(interpretation), RowJson),
            confidence = (float)interpretation.IntentConfidence,
            resultCounts = JsonSerializer.Serialize(ResultCountsOf(results, radiusKm), RowJson)
        };
        const string failure = "Could not keep a query interpretation sample";
        await writer.WriteAsync(BestEffortWork.InterpretationSample, failure, logger, (connection, limit) =>
            connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO search.query_interpretations
                  (id, raw_query, normalized, detected_locale, interpreted, confidence, result_counts)
                VALUES (@id, @rawQuery, @normalized, @detectedLocale, @interpreted::jsonb, @confidence,
                        @resultCounts::jsonb)
                """, sample, cancellationToken: limit)), ct);
    }

    /// <summary>The interpretation's components with their exact confidences (SRCH-03.3).</summary>
    private static object InterpretedOf(QueryInterpretation interpretation) => new
    {
        intent = SearchCards.IntentName(interpretation.Intent),
        keywords = interpretation.Keywords.Select(keyword => keyword.Text),
        categories = interpretation.Categories.Select(category => new { category.Id, category.Confidence }),
        categorySuggestion = interpretation.CategorySuggestion is { } suggested
            ? new { suggested.Id, suggested.Confidence }
            : null,
        location = interpretation.Location is { } place ? new { place.LocalityId, place.Confidence } : null,
        locationSuggestion = interpretation.LocationSuggestion is { } offered
            ? new { offered.LocalityId, offered.Confidence }
            : null,
        brand = interpretation.Brand is { } brand ? new { brand.Name, brand.Confidence } : null,
        modelKeys = interpretation.ModelKeys,
        searchedFor = interpretation.SearchedFor?.Shown,
        queryPlace = ChoiceNameOf(interpretation.PlaceChoice)
    };

    /// <summary>
    /// DEC-026 item 4: a place the visitor took or turned off isn't the interpreter's doing, and the thresholds are
    /// tuned from both (A-09). Null when the choice changed nothing.
    /// </summary>
    internal static string? ChoiceNameOf(PlaceChoiceEffect? effect) => effect switch
    {
        PlaceChoiceEffect.TurnedOff => SearchRequestReader.QueryPlaceOff,
        PlaceChoiceEffect.OfferTaken => "OFFERED",
        _ => null
    };

    private static object ResultCountsOf(IReadOnlyList<RankedResult> results, int radiusKm) => new
    {
        radiusKm,
        total = results.Count,
        exactOffer = results.Count(result => result.Kind == ResultKind.ExactOffer),
        provider = results.Count(result => result.Kind == ResultKind.Provider),
        potentialSeller = results.Count(result => result.Kind == ResultKind.PotentialSeller)
    };
}
