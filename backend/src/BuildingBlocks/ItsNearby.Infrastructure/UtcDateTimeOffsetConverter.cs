using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ItsNearby.Infrastructure;

/// <summary>
/// DB-00.2: every timestamp in the API is UTC. Writes ISO 8601 with a "Z" suffix (2026-11-29T10:15:30.123Z)
/// instead of "+00:00"; reads any ISO 8601 offset.
/// </summary>
public sealed class UtcDateTimeOffsetConverter : JsonConverter<DateTimeOffset>
{
    private const string UtcFormat = "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'";

    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetDateTimeOffset();

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.UtcDateTime.ToString(UtcFormat, CultureInfo.InvariantCulture));
}
