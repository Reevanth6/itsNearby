using System.Text.Json.Serialization;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Catalog;

/// <summary>What an owner says of a rental (RENT-03; <c>offers.rental_status</c>, migration 0071).</summary>
public static class RentalStatuses
{
    public const string Available = "AVAILABLE";
    public const string FromDate = "FROM_DATE";
    public const string Unavailable = "UNAVAILABLE";

    public static readonly IReadOnlyList<string> All = [Available, FromDate, Unavailable];
}

/// <summary>
/// What a rental reads as now: the three statuses, or one of these when what the owner said can't be taken as current.
/// </summary>
public static class RentalStates
{
    /// <summary>The day it was to be back has come, and the owner hasn't said that it is (DEC-086 item 2).</summary>
    public const string DueBack = "DUE_BACK";

    /// <summary>Never said, or "available" longer ago than the window (DEC-086 item 1, INV-06).</summary>
    public const string NotConfirmed = "NOT_CONFIRMED";
}

/// <summary>An availability as stored, with its confirmation where that counts (S-9), else null.</summary>
public sealed record RentalFact(string? Status, DateOnly? AvailableFrom, DateTimeOffset? ConfirmedAt);

/// <summary>A rental's availability in an answer: guests and owners read the same state.</summary>
/// <param name="State">One of <see cref="RentalStatuses"/> or <see cref="RentalStates"/>.</param>
/// <param name="AvailableFrom">With <c>FROM_DATE</c> and <c>DUE_BACK</c>: the date, in India.</param>
/// <param name="ConfirmedAt">When the owner last said it.</param>
/// <param name="CurrentUntil">With <c>AVAILABLE</c>: when it stops being current.</param>
public sealed record RentalAvailabilityDto(
    string State,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? AvailableFrom,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ConfirmedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? CurrentUntil);

/// <summary>The availability an API-50.6 AVAILABILITY confirmation carries, as sent.</summary>
public sealed record RentalChange(string? Status, DateOnly? AvailableFrom);

/// <summary>
/// ST-111 (RENT-03, RENT-04, DEC-086): the one rule that says what a rental reads as at a moment, never stored
/// (SM-05), and the checks of a new one. <c>OfferRows.ListAsync</c> states the first again in SQL, for
/// STALE_AVAILABILITY; a test pins that both agree.
/// </summary>
public static class RentalAvailability
{
    public static RentalAvailabilityDto StateOf(RentalFact fact, TimeSpan window, DateTimeOffset now)
    {
        if (fact.ConfirmedAt is not { } confirmedAt)
            return new RentalAvailabilityDto(RentalStates.NotConfirmed, null, null, null);
        return fact.Status switch
        {
            RentalStatuses.Available when now - confirmedAt <= window =>
                new RentalAvailabilityDto(RentalStatuses.Available, null, confirmedAt, confirmedAt + window),
            RentalStatuses.FromDate => new RentalAvailabilityDto(
                IndiaWeek.LocalDate(now) < fact.AvailableFrom ? RentalStatuses.FromDate : RentalStates.DueBack,
                fact.AvailableFrom, confirmedAt, null),
            RentalStatuses.Unavailable =>
                new RentalAvailabilityDto(RentalStatuses.Unavailable, null, confirmedAt, null),
            _ => new RentalAvailabilityDto(RentalStates.NotConfirmed, null, confirmedAt, null)
        };
    }

    /// <summary>
    /// What is wrong with a new availability: it is for a rental, one of the three statuses, and has a date after today
    /// in India, at most <c>Catalog:MaxValidityDays</c> ahead, only with <c>FROM_DATE</c>.
    /// </summary>
    public static IReadOnlyList<FieldError> Check(RentalChange change, CategoryRules? rules, DateTimeOffset now,
        CatalogOptions options)
    {
        if (rules is null || !RentalRules.IsRental(rules)) return [Error("fields", FieldCodes.NotARental)];
        if (change.Status is null) return [Error("availability", FieldCodes.Required)];
        if (change.Status != RentalStatuses.FromDate)
            return change.AvailableFrom is null ? [] : [Error("availableFrom", FieldCodes.Invalid)];
        if (change.AvailableFrom is not { } from) return [Error("availableFrom", FieldCodes.Required)];
        var today = IndiaWeek.LocalDate(now);
        return from > today && from <= today.AddDays(options.MaxValidityDays)
            ? []
            : [Error("availableFrom", FieldCodes.OutOfRange)];
    }

    private static FieldError Error(string field, string code) => new(field, code, "This value is not valid here.");
}
