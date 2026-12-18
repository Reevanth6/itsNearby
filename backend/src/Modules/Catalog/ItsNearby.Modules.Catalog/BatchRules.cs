using System.Text.Json;
using System.Text.RegularExpressions;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// Class batches (08 G-3, design §6): at most <c>Catalog:MaxBatchesPerOffer</c>, each with its days, its hours in
/// Asia/Kolkata (end after start on the same day), and optional age group, level and note. Information only (D001,
/// INV-01): no seats or booking field is read, and anything else a batch holds is dropped, not stored.
/// </summary>
public static partial class BatchRules
{
    /// <summary>The week's days, as batches name them.</summary>
    public static readonly string[] Days = ["MON", "TUE", "WED", "THU", "FRI", "SAT", "SUN"];

    /// <summary>The class attributes' codes (0015, DEC-012 §6): a batch's age group and level use the same.</summary>
    public static readonly string[] AgeGroups = ["UNDER_5", "AGE_5_TO_12", "AGE_13_TO_17", "ADULTS", "ALL_AGES"];

    public static readonly string[] Levels = ["BEGINNER", "INTERMEDIATE", "ADVANCED", "ALL_LEVELS"];

    public const int MaxNoteLength = 100;

    public static IReadOnlyList<OfferBatchDto> Read(JsonElement batches, FieldCheck check)
    {
        if (batches.GetArrayLength() > check.Options.MaxBatchesPerOffer)
        {
            check.Fail("batches", FieldCodes.TooMany);
            return [];
        }
        return batches.EnumerateArray().Select((batch, index) => BatchOf(batch, $"batches[{index}]", check))
            .OfType<OfferBatchDto>().ToList();
    }

    private static OfferBatchDto? BatchOf(JsonElement batch, string field, FieldCheck check)
    {
        if (batch.ValueKind != JsonValueKind.Object)
        {
            check.Fail(field, FieldCodes.Invalid);
            return null;
        }
        var days = DaysOf(batch, $"{field}.days", check);
        var start = TimeOf(batch, "startTime", field, check);
        var end = TimeOf(batch, "endTime", field, check);
        if (start is not null && end is not null && string.CompareOrdinal(end, start) <= 0)
            check.Fail($"{field}.endTime", FieldCodes.Invalid);
        var note = check.Text(OptionalText(batch, "note", field, check),
            new TextRule($"{field}.note", 1, MaxNoteLength));
        return new OfferBatchDto(days, start ?? "", end ?? "", Code(batch, "ageGroup", AgeGroups, field, check),
            Code(batch, "level", Levels, field, check), note.Value);
    }

    /// <summary>1 to 7 distinct days, kept in the week's order.</summary>
    private static IReadOnlyList<string> DaysOf(JsonElement batch, string field, FieldCheck check)
    {
        if (!batch.TryGetProperty("days", out var days) || days.ValueKind != JsonValueKind.Array)
        {
            check.Fail(field, FieldCodes.Required);
            return [];
        }
        var named = days.EnumerateArray().Select(day => day.ValueKind == JsonValueKind.String ? day.GetString() : null)
            .ToList();
        if (named.Count == 0 || named.Any(day => !Days.Contains(day)) || named.Distinct().Count() != named.Count)
            check.Fail(field, FieldCodes.Invalid);
        return Days.Where(day => named.Contains(day)).ToList();
    }

    private static string? TimeOf(JsonElement batch, string name, string field, FieldCheck check)
    {
        if (batch.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            && TimeRegex().IsMatch(value.GetString()!))
            return value.GetString();
        check.Fail($"{field}.{name}", FieldCodes.Invalid);
        return null;
    }

    private static Field<string?> OptionalText(JsonElement batch, string name, string field, FieldCheck check)
    {
        if (!batch.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null) return default;
        if (value.ValueKind == JsonValueKind.String) return Field<string?>.Sent(value.GetString());
        check.Fail($"{field}.{name}", FieldCodes.Invalid);
        return default;
    }

    private static string? Code(JsonElement batch, string name, string[] codes, string field, FieldCheck check)
    {
        var text = OptionalText(batch, name, field, check).Value;
        if (text is null || codes.Contains(text)) return text;
        check.Fail($"{field}.{name}", FieldCodes.Invalid);
        return null;
    }

    [GeneratedRegex(@"^(?:[01][0-9]|2[0-3]):[0-5][0-9]\z")]
    private static partial Regex TimeRegex();
}
