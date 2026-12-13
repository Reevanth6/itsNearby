using System.Text.Json;
using System.Text.RegularExpressions;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// The privacy scanner's reads of a JSON answer (security review ST-040 S-1, S-5): every property name and every
/// string value at any depth, and the shapes of a phone number.
/// </summary>
internal static partial class JsonScan
{
    /// <summary>Every property name at any depth.</summary>
    public static IEnumerable<string> KeysOf(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject()
            .SelectMany(property => KeysOf(property.Value).Prepend(property.Name)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(KeysOf),
        _ => [],
    };

    /// <summary>Every string value at any depth.</summary>
    public static IEnumerable<string> StringValuesOf(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject().SelectMany(property => StringValuesOf(property.Value)),
        JsonValueKind.Array => element.EnumerateArray().SelectMany(StringValuesOf),
        JsonValueKind.String => [element.GetString() ?? ""],
        _ => [],
    };

    /// <summary>
    /// Whether a string value holds a phone's shape. An id never does: a random UUIDv7 can hold ten digits that
    /// start with 6-9 (…-674227146296), which failed a privacy scan now and then (ST-040 slice 2, 2026-12-13).
    /// </summary>
    public static bool HoldsAPhone(string value) => !Guid.TryParse(value, out _) && PhoneShape().IsMatch(value);

    /// <summary>An Indian mobile or Bengaluru landline, with or without +91 (ck_contact_value's shapes).</summary>
    [GeneratedRegex(@"(\+?91)?[6-9][0-9]{9}|(\+?91)?80[0-9]{8}")]
    private static partial Regex PhoneShape();
}
