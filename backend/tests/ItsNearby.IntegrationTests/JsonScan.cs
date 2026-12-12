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

    /// <summary>An Indian mobile or Bengaluru landline, with or without +91 (ck_contact_value's shapes).</summary>
    [GeneratedRegex(@"(\+?91)?[6-9][0-9]{9}|(\+?91)?80[0-9]{8}")]
    public static partial Regex PhoneShape();
}
