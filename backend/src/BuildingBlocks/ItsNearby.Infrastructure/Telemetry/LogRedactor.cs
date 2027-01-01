using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Npgsql;

namespace ItsNearby.Infrastructure.Telemetry;

/// <summary>
/// The text rules of the log redaction (ARC-09.1; ST-082 design §11, security review S-2, S-3). Code still masks at
/// the source (ARC-06.4); this is the net under it, run on every record that leaves the process. Free text (an
/// address, a grievance, a search) can't be recognised by a pattern, so those fields are dropped by name instead.
/// Each pattern only runs when a cheap count says it could match (architect review A-1 (g)).
/// </summary>
public static partial class LogRedactor
{
    /// <summary>What a dropped value becomes.</summary>
    public const string Redacted = "[redacted]";

    /// <summary>A masked phone keeps its last 4 digits (ARC-09.1), in the shape PhoneNumbers.Mask writes.</summary>
    public const string MaskedPhonePrefix = "+91XXXXXX";

    private const int PhoneDigits = 10;
    private const int VisiblePhoneDigits = 4;
    private const int LowestMobileFirstDigit = 6;
    private const int CoordinateDecimals = 3;
    // A coordinate the patterns round has at least 4 decimals and one whole digit.
    private const int CoordinateMinimumDigits = 5;
    // "a@b.cd" is the shortest email the pattern takes, and no phone or coordinate is shorter.
    private const int ShortestCandidateLength = 5;

    /// <summary>The text with emails, coordinates and phone numbers masked; other text unchanged.</summary>
    public static string Redact(string text)
    {
        if (text.Length < ShortestCandidateLength) return text;
        var (digitCount, hasAt) = Inspect(text);
        var result = text;
        if (hasAt) result = EmailRegex().Replace(result, match => "***@" + match.Groups["domain"].Value);
        if (digitCount >= CoordinateMinimumDigits)
        {
            result = CoordinatePairRegex().Replace(result, RoundPair);
            result = NamedCoordinateRegex().Replace(result, RoundNamed);
        }
        if (digitCount >= PhoneDigits) result = MaskPhones(result);
        return result;
    }

    /// <summary>
    /// A field whose value is never logged, whatever it holds (05 §5.1 forbidden fields, design §11): addresses,
    /// private and evidence fields, descriptions, contacts, search text, codes and secrets. Case and <c>_</c>/<c>-</c>
    /// are ignored, so <c>address_line1</c>, <c>AddressLine1</c> and <c>addressLine1</c> are one name.
    /// </summary>
    public static bool IsDroppedField(string name)
    {
        var key = KeyOf(name);
        return key.StartsWith("address", StringComparison.Ordinal) || key.Contains("private", StringComparison.Ordinal)
               || key.StartsWith("evidence", StringComparison.Ordinal)
               || key.StartsWith("contact", StringComparison.Ordinal)
               || key.StartsWith("otp", StringComparison.Ordinal) || key.EndsWith("token", StringComparison.Ordinal)
               || key.Contains("password", StringComparison.Ordinal) || key.Contains("secret", StringComparison.Ordinal)
               || key is "description" or "q" or "query" or "code" or "authorization";
    }

    /// <summary>A field that holds one coordinate, rounded to 3 decimals (about 110 m).</summary>
    public static bool IsCoordinateField(string name) =>
        CoordinateFields.Contains(KeyOf(name));

    private static readonly FrozenSet<string> CoordinateFields =
        FrozenSet.ToFrozenSet(["lat", "lng", "lon", "latitude", "longitude"], StringComparer.Ordinal);

    /// <summary>A field that holds a user id, which leaves the process as its keyed hash (DEC-049 Q6).</summary>
    public static bool IsUserIdField(string name) => KeyOf(name).EndsWith("userid", StringComparison.Ordinal);

    /// <summary>
    /// A log template may not name these (the architecture test): the dropped fields, and phones and emails unless the
    /// name says the value is already masked (<c>{MaskedPhone}</c>).
    /// </summary>
    public static bool IsForbiddenTemplateName(string name)
    {
        var key = KeyOf(name);
        if (key.StartsWith("masked", StringComparison.Ordinal)) return false;
        return IsDroppedField(name) || key.Contains("phone", StringComparison.Ordinal)
               || key.Contains("email", StringComparison.Ordinal) || key.Contains("mobile", StringComparison.Ordinal);
    }

    /// <summary>
    /// An exception as it may leave the process (S-3): each type with its redacted message, then the stack frames.
    /// A <see cref="PostgresException"/> keeps its SQLSTATE and constraint, never <c>Detail</c> or <c>Where</c>, which
    /// quote row values that no pattern can recognise (a name, an address).
    /// </summary>
    public static string RedactException(Exception exception) => RedactException(exception, Redact);

    /// <summary>
    /// As <see cref="RedactException(Exception)"/>, each message through <paramref name="redactText"/> (the redaction
    /// with the privacy canary's watch in front of the patterns, security review S-20).
    /// </summary>
    public static string RedactException(Exception exception, Func<string, string> redactText)
    {
        var text = new StringBuilder();
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (text.Length > 0) text.Append(" ---> ");
            text.Append(current.GetType().FullName).Append(": ").Append(redactText(MessageTextOf(current)));
            if (current is PostgresException postgres)
                text.Append(" (SQLSTATE ").Append(postgres.SqlState).Append(", constraint ")
                    .Append(postgres.ConstraintName ?? "none").Append(')');
        }
        for (var current = exception; current is not null; current = current.InnerException)
            if (current.StackTrace is { } frames) text.Append('\n').Append(frames);
        return text.ToString();
    }

    /// <summary>
    /// An exception's message, redacted. A <see cref="PostgresException"/>'s message adds its <c>Detail</c>, so only
    /// its SQLSTATE and message text are taken.
    /// </summary>
    public static string RedactMessage(Exception exception) => Redact(MessageTextOf(exception));

    /// <summary>The text of an exception's message that may leave the process, before the patterns.</summary>
    public static string MessageTextOf(Exception exception) => exception is PostgresException postgres
        ? $"{postgres.SqlState}: {postgres.MessageText}"
        : exception.Message;

    /// <summary>A coordinate value rounded to 3 decimals; anything else that isn't a number is dropped.</summary>
    public static object RoundCoordinate(object value) => value switch
    {
        double number => Math.Round(number, CoordinateDecimals),
        float number => Math.Round((double)number, CoordinateDecimals),
        decimal number => Math.Round(number, CoordinateDecimals),
        string text when double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) =>
            Math.Round(number, CoordinateDecimals),
        _ => Redacted
    };

    private static string KeyOf(string name)
    {
        var lower = name.ToLowerInvariant();
        return lower.AsSpan().IndexOfAny('_', '-') < 0 ? lower : lower.Replace("_", "").Replace("-", "");
    }

    private static (int DigitCount, bool HasAt) Inspect(string text)
    {
        var digitCount = 0;
        var hasAt = false;
        foreach (var character in text)
        {
            if (char.IsDigit(character)) digitCount++;
            else if (character is '@' or '＠') hasAt = true;
        }
        return (digitCount, hasAt);
    }

    /// <summary>
    /// Every phone masked in the text around the ids and git commits. An id is mostly digits and hyphens, so about 1 in
    /// 30 held ten that read as a mobile number (BUG-077), as 1 commit in 23 did (ST-088 M-14). Each piece is masked by
    /// itself: a phone beside an id still goes.
    /// </summary>
    private static string MaskPhones(string text)
    {
        var masked = new StringBuilder(text.Length);
        var pieceStart = 0;
        foreach (Match id in IdRegex().Matches(text))
        {
            masked.Append(PhoneRegex().Replace(text[pieceStart..id.Index], MaskPhone)).Append(id.Value);
            pieceStart = id.Index + id.Length;
        }
        return masked.Append(PhoneRegex().Replace(text[pieceStart..], MaskPhone)).ToString();
    }

    /// <summary>
    /// Ten national digits, after up to 4 more (the regex finds them in any script). With a prefix of 91, 0091 or 0
    /// the whole number is masked, landlines too; otherwise only a mobile's ten (first digit 6–9) are, and the digits
    /// before them stay, so a 10-digit count, a timestamp or a longer id keeps its value.
    /// </summary>
    private static string MaskPhone(Match match)
    {
        var digitPositions = new List<int>(match.Length);
        var digits = new StringBuilder(match.Length);
        for (var position = 0; position < match.Length; position++)
        {
            if (!char.IsDigit(match.Value[position])) continue;
            digitPositions.Add(position);
            digits.Append((char)('0' + CharUnicodeInfo.GetDecimalDigitValue(match.Value[position])));
        }
        var prefix = digits.ToString(0, digits.Length - PhoneDigits);
        var national = digits.ToString(prefix.Length, PhoneDigits);
        if (prefix is "91" or "0091" or "0") return MaskedPhonePrefix + national[^VisiblePhoneDigits..];
        if (national[0] - '0' < LowestMobileFirstDigit) return match.Value;
        return match.Value[..digitPositions[prefix.Length]] + MaskedPhonePrefix + national[^VisiblePhoneDigits..];
    }

    private static string RoundPair(Match match) =>
        $"{Round(match.Groups["lat"].Value)},{Round(match.Groups["lon"].Value)}";

    private static string RoundNamed(Match match) =>
        match.Groups["name"].Value + match.Groups["separator"].Value + Round(match.Groups["value"].Value);

    private static string Round(string coordinate) =>
        Math.Round(double.Parse(coordinate, CultureInfo.InvariantCulture), CoordinateDecimals)
            .ToString("0.000", CultureInfo.InvariantCulture);

    // \d is any script's digit (Kannada, Devanagari, full-width); separators are spaces and hyphens.
    [GeneratedRegex(@"(?<!\d)(?:[+＋]\s?)?(?:\d[\s-]?){0,4}\d(?:[\s-]?\d){9}(?!\d)")]
    private static partial Regex PhoneRegex();

    // An id in its whole shape (8-4-4-4-12), or a commit (40, with a letter), and nothing longer: a run of digits that
    // only looks like one is masked.
    [GeneratedRegex("(?<![0-9A-Za-z])(?:[0-9A-Fa-f]{8}(?:-[0-9A-Fa-f]{4}){3}-[0-9A-Fa-f]{12}"
                    + "|(?=[0-9]{0,39}[a-f])[0-9a-f]{40})(?![0-9A-Za-z])")]
    private static partial Regex IdRegex();

    [GeneratedRegex(@"[^\s@＠<>""',;:()\[\]]+[@＠](?<domain>[^\s@＠<>""',;:()\[\]]+\.[^\s@＠<>""',;:()\[\]]{2,})")]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"(?<![0-9.])(?<lat>-?[0-9]{1,2}\.[0-9]{4,})\s*,\s*(?<lon>-?[0-9]{1,3}\.[0-9]{4,})(?![0-9])")]
    private static partial Regex CoordinatePairRegex();

    [GeneratedRegex(
        @"(?<name>\b(?:lat|lng|lon|latitude|longitude))(?<separator>[""']?\s*[=:]\s*)(?<value>-?[0-9]{1,3}\.[0-9]{4,})",
        RegexOptions.IgnoreCase)]
    private static partial Regex NamedCoordinateRegex();
}
