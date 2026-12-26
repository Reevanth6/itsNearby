using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Identity;

/// <summary>
/// ID-05.3, DEC-092: the file a person downloads, from every module's <see cref="IPersonalDataPart"/> (ST-115 design
/// §4). All of it or none: a part that fails fails the file, and the job tries again. It starts with what it leaves
/// out.
/// </summary>
public sealed class DataFileBuilder(IEnumerable<IPersonalDataPart> parts)
{
    /// <summary>Versioned, so that clients and support can read an old file. 1 held Identity's data only.</summary>
    public const int CurrentFormat = 2;

    // Read by people: a phone's +, an apostrophe and Kannada stay as they are. It is served as an attachment of
    // application/json with nosniff, and no page puts it into its HTML.
    private static readonly JsonSerializerOptions FileJson = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, WriteIndented = true
    };

    public async Task<string> BuildAsync(PersonalDataReader reader, DateTimeOffset now, CancellationToken ct)
    {
        var sections = new List<KeyValuePair<string, JsonNode?>>();
        foreach (var part in parts)
            sections.Add(new(part.Section, await ReadPartAsync(part, reader, ct)));
        return new JsonObject([
            new("format", CurrentFormat), new("exportedAt", now), new("about", ToJson(DataFileNotes.All)),
            new("shortened", ToJson(reader.Shortened)), .. sections
        ]).ToJsonString(FileJson);
    }

    private static async Task<JsonNode?> ReadPartAsync(IPersonalDataPart part, PersonalDataReader reader,
        CancellationToken ct)
    {
        try
        {
            return ToJson(await part.ReadAsync(reader, ct));
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            throw new PersonalDataPartException(part.Section, error);
        }
    }

    private static JsonNode? ToJson(object value) => JsonSerializer.SerializeToNode(value, value.GetType(), FileJson);
}

/// <summary>
/// A part of the file failed. The job keeps this message and logs it, and the error behind it may quote what it read
/// ("the input string '...' was not in a correct format"). So only its type and its stack are in it, which hold names
/// of code and never a value; not the error itself (security review ST-115 S-10).
/// </summary>
public sealed class PersonalDataPartException(string section, Exception error)
    : Exception($"The part '{section}' of a data file failed with {error.GetType().Name}.\n{error.StackTrace}");

/// <summary>
/// What the file says first: what it holds, what it leaves out and why (DEC-092). In both languages, as the file may be
/// read by someone else than the person who asked for it.
/// </summary>
public static class DataFileNotes
{
    public static readonly DataFileNote All = new(
        [
            "This file holds what StepNear keeps about you.",
            "The papers and photos you uploaded are not in it, only their kind and dates. For a copy of them,"
            + " write to us on the page 'Raise or check a grievance'.",
            "Our staff's private notes about a claim, and the marks we make against misuse, are not in it.",
            "It does not name our staff or the other people who run your shop, or say what others told us about you.",
            "What you reported as wrong about a shop is kept without your account, so we can't tell which reports are"
            + " yours.",
            "Codes and sign-in keys are not in it. The record of the codes we sent you is kept for a day.",
            "Of a shop you once added and no longer run, it holds only the name.",
            "A list has at most 5,000 entries, the newest. 'shortened' names the lists that had more."
        ],
        [
            "StepNear ನಿಮ್ಮ ಬಗ್ಗೆ ಇಟ್ಟುಕೊಂಡಿರುವ ಮಾಹಿತಿ ಈ ಫೈಲ್‌ನಲ್ಲಿದೆ.",
            "ನೀವು ಅಪ್‌ಲೋಡ್ ಮಾಡಿದ ದಾಖಲೆಗಳು ಮತ್ತು ಫೋಟೋಗಳು ಇದರಲ್ಲಿಲ್ಲ; ಅವುಗಳ ವಿಧ ಮತ್ತು ದಿನಾಂಕ ಮಾತ್ರ ಇದೆ."
            + " ಅವುಗಳ ಪ್ರತಿ ಬೇಕಿದ್ದರೆ 'Raise or check a grievance' ಪುಟದಲ್ಲಿ ನಮಗೆ ಬರೆಯಿರಿ.",
            "ಕ್ಲೇಮ್ ಬಗ್ಗೆ ನಮ್ಮ ಸಿಬ್ಬಂದಿಯ ಖಾಸಗಿ ಟಿಪ್ಪಣಿಗಳು ಮತ್ತು ದುರ್ಬಳಕೆ ತಡೆಯಲು ನಾವು ಮಾಡುವ ಗುರುತುಗಳು ಇದರಲ್ಲಿಲ್ಲ.",
            "ನಮ್ಮ ಸಿಬ್ಬಂದಿಯ ಅಥವಾ ನಿಮ್ಮ ಅಂಗಡಿ ನಡೆಸುವ ಇತರರ ಹೆಸರು, ಹಾಗೂ ಇತರರು ನಿಮ್ಮ ಬಗ್ಗೆ ಹೇಳಿದ್ದು ಇದರಲ್ಲಿಲ್ಲ.",
            "ಅಂಗಡಿಯ ಬಗ್ಗೆ ನೀವು ತಪ್ಪೆಂದು ವರದಿ ಮಾಡಿದ್ದನ್ನು ನಿಮ್ಮ ಖಾತೆಯ ಹೆಸರಿಲ್ಲದೆ ಇಡುತ್ತೇವೆ; ಆದ್ದರಿಂದ ಯಾವ ವರದಿಗಳು"
            + " ನಿಮ್ಮವೆಂದು ನಮಗೆ ತಿಳಿಯುವುದಿಲ್ಲ.",
            "ಕೋಡ್‌ಗಳು ಮತ್ತು ಸೈನ್-ಇನ್ ಕೀಲಿಗಳು ಇದರಲ್ಲಿಲ್ಲ. ನಿಮಗೆ ಕಳುಹಿಸಿದ ಕೋಡ್‌ಗಳ ದಾಖಲೆಯನ್ನು ಒಂದು ದಿನ ಇಡುತ್ತೇವೆ.",
            "ನೀವು ಹಿಂದೆ ಸೇರಿಸಿ ಈಗ ನಡೆಸದಿರುವ ಅಂಗಡಿಯ ಹೆಸರು ಮಾತ್ರ ಇದರಲ್ಲಿದೆ.",
            "ಒಂದು ಪಟ್ಟಿಯಲ್ಲಿ ಹೆಚ್ಚೆಂದರೆ 5,000 ಹೊಸ ನಮೂದುಗಳಿವೆ. ಅದಕ್ಕಿಂತ ಹೆಚ್ಚಿದ್ದ ಪಟ್ಟಿಗಳ ಹೆಸರು 'shortened' ನಲ್ಲಿದೆ."
        ]);
}

public sealed record DataFileNote(IReadOnlyList<string> En, IReadOnlyList<string> Kn);
