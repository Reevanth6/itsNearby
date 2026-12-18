using System.Collections;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;

namespace ItsNearby.Infrastructure.Telemetry;

/// <summary>A log record as it may leave the process: every value redacted, the message rendered from them.</summary>
public sealed record RedactedLogRecord(string Module, string Message,
    IReadOnlyList<KeyValuePair<string, object?>> Attributes, IReadOnlyList<KeyValuePair<string, object?>> Scopes,
    string? Exception);

/// <summary>
/// The one redaction step both log outputs take (ST-082 design §11, architect review A-1 (a), (b)): the OTLP log
/// processor (<see cref="RedactingLogProcessor"/>) and the JSON console (<see cref="JsonLogFormatter"/>). Values are
/// redacted by their field's name first (dropped, rounded, user id hashed), then by <see cref="LogRedactor"/>'s
/// patterns; the message is rendered again from the redacted values, so a dropped value can't survive in it. When the
/// privacy canary is configured, every text that leaves is shown to its <see cref="CanaryLogWatch"/> just before the
/// patterns run (security review S-20), and the template as it is.
/// </summary>
public sealed class LogRedaction(UserIdHasher userIds, CanaryLogWatch? canaryWatch = null)
{
    /// <summary>The key MEL gives the message template among a record's values.</summary>
    public const string OriginalFormat = "{OriginalFormat}";

    /// <summary>
    /// Fields named like a dropped one that hold the host's own data, by the category and the exact template that log
    /// them: the hosting lifetime's "Now listening on: {address}" is the server's listen URL. Only text is kept, and
    /// it still goes through the patterns; any other value of such a field is dropped as usual. The template is part
    /// of the match (security review S-18), so other code that names its logger after the hosting lifetime can't
    /// keep an address it logs.
    /// </summary>
    private static readonly HashSet<(string Category, string Template, string Field)> HostFields =
        [("Microsoft.Hosting.Lifetime", "Now listening on: {address}", "address")];

    /// <summary>A record's values, redacted, in their order; the template stays as it is.</summary>
    public List<KeyValuePair<string, object?>> RedactValues(IEnumerable<KeyValuePair<string, object?>> values,
        string? category = null)
    {
        var all = values.ToList();
        var template = all.FirstOrDefault(value => value.Key == OriginalFormat).Value as string;
        return all.Select(value => new KeyValuePair<string, object?>(value.Key, value.Key switch
        {
            OriginalFormat => value.Value,
            _ when IsHostField(category, template, value.Key) && value.Value is string text => RedactText(text),
            _ => RedactValue(value.Key, value.Value)
        })).ToList();
    }

    private static bool IsHostField(string? category, string? template, string field) =>
        category is not null && template is not null && HostFields.Contains((category, template, field));

    /// <summary>
    /// One value, by its field's name and then by its text; <paramref name="surface"/> is where the canary counts it.
    /// </summary>
    public object? RedactValue(string name, object? value, string surface = CanarySurfaces.Log)
    {
        if (value is null) return null;
        if (LogRedactor.IsDroppedField(name)) return LogRedactor.Redacted;
        if (LogRedactor.IsCoordinateField(name)) return LogRedactor.RoundCoordinate(value);
        if (LogRedactor.IsUserIdField(name)) return userIds.HashOf(value);
        return value switch
        {
            string text => RedactText(text, surface),
            bool or byte or short or ushort or int or uint or double or float or Guid or DateTime or DateTimeOffset
                or TimeSpan or Enum => value,
            // A list's items are redacted as its text; a long or a decimal can hold a whole phone number.
            IEnumerable items =>
                RedactText(string.Join(", ", items.Cast<object?>().Select(LogTemplate.TextOf)), surface),
            _ => RedactText(LogTemplate.TextOf(value), surface)
        };
    }

    /// <summary>
    /// Text through the patterns, shown first to the canary's watch, which counts a marker on
    /// <paramref name="surface"/> even where a pattern would mask it (security review S-20).
    /// </summary>
    public string RedactText(string text, string surface = CanarySurfaces.Log)
    {
        canaryWatch?.Inspect(text, surface);
        return LogRedactor.Redact(text);
    }

    /// <summary>
    /// The message from the redacted values: the template rendered again when there is one, else the formatted text
    /// with the patterns applied.
    /// </summary>
    public string MessageOf(IReadOnlyList<KeyValuePair<string, object?>> redactedValues, string? formatted)
    {
        if (redactedValues.FirstOrDefault(value => value.Key == OriginalFormat).Value is not string template)
            return RedactText(formatted ?? "");
        // The template leaves as it is, so the watch reads it too.
        canaryWatch?.Inspect(template, CanarySurfaces.Log);
        return LogTemplate.Render(template, redactedValues);
    }

    /// <summary>The scopes open on this call, each value redacted (A-1 (b)); a scope that isn't a list of values
    /// becomes its redacted text under <c>scope</c>.</summary>
    public List<KeyValuePair<string, object?>> RedactScopes(IExternalScopeProvider? scopeProvider)
    {
        var scopes = new List<KeyValuePair<string, object?>>();
        scopeProvider?.ForEachScope((scope, redaction) =>
        {
            if (scope is IEnumerable<KeyValuePair<string, object?>> values)
                scopes.AddRange(redaction.RedactValues(values).Where(value => value.Key != OriginalFormat));
            else if (scope is not null)
                scopes.Add(new("scope", redaction.RedactText(LogTemplate.TextOf(scope))));
        }, this);
        return scopes;
    }

    /// <summary>The whole record, redacted.</summary>
    public RedactedLogRecord Redact(string category, IEnumerable<KeyValuePair<string, object?>>? values,
        string? formatted, IExternalScopeProvider? scopeProvider, Exception? exception)
    {
        var attributes = RedactValues(values ?? [], category);
        var record = new RedactedLogRecord(ModuleOf(category), MessageOf(attributes, formatted),
            attributes.Where(value => value.Key != OriginalFormat).ToList(), RedactScopes(scopeProvider),
            exception is null ? null : LogRedactor.RedactException(exception, text => RedactText(text)));
        return record;
    }

    /// <summary>
    /// The module a logger belongs to (05 §5.1): <c>Search</c> for <c>ItsNearby.Modules.Search.…</c>, <c>Worker</c>
    /// for <c>ItsNearby.Worker.…</c>, else the category's first two parts (<c>Microsoft.AspNetCore</c>).
    /// </summary>
    public static string ModuleOf(string category)
    {
        var parts = category.Split('.');
        if (parts is ["ItsNearby", "Modules", var module, ..]) return module;
        if (parts is ["ItsNearby", var part, ..]) return part;
        return parts.Length > 1 ? $"{parts[0]}.{parts[1]}" : category;
    }
}

/// <summary>
/// User ids leave the process as HMAC-SHA256 of the UUID, keyed by <c>Telemetry:UserIdHashKey</c> (DEC-049 Q6,
/// security review S-11): one user's records still join up, but not to the account without the key.
/// </summary>
public sealed class UserIdHasher(byte[] key)
{
    /// <summary>The hash of a user id; a value that isn't a UUID is dropped.</summary>
    public object HashOf(object userId)
    {
        Guid? id = userId switch
        {
            Guid guid => guid,
            string text when Guid.TryParse(text, out var parsed) => parsed,
            _ => null
        };
        if (id is null) return LogRedactor.Redacted;
        return Convert.ToHexStringLower(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(id.Value.ToString("D"))));
    }
}

/// <summary>
/// Renders a MEL message template (<c>{Name}</c>, <c>{Name:format}</c>, <c>{{</c>) from given values.
/// </summary>
public static class LogTemplate
{
    /// <summary>
    /// Holes are filled by position, as MEL fills them; a template whose hole count doesn't match its values keeps
    /// the hole as written.
    /// </summary>
    public static string Render(string template, IReadOnlyList<KeyValuePair<string, object?>> values)
    {
        var text = new StringBuilder(template.Length);
        var holeIndex = 0;
        for (var position = 0; position < template.Length; position++)
        {
            var character = template[position];
            if (character is '{' or '}' && position + 1 < template.Length && template[position + 1] == character)
            {
                text.Append(character);
                position++;
                continue;
            }
            var holeEnd = character == '{' ? template.IndexOf('}', position) : -1;
            if (holeEnd < 0)
            {
                text.Append(character);
                continue;
            }
            var hole = template.AsSpan(position + 1, holeEnd - position - 1);
            text.Append(holeIndex < values.Count ? Format(values[holeIndex].Value, hole) : "{" + hole.ToString() + "}");
            holeIndex++;
            position = holeEnd;
        }
        return text.ToString();
    }

    private static string Format(object? value, ReadOnlySpan<char> hole)
    {
        var formatStart = hole.IndexOf(':');
        var format = formatStart < 0 ? null : hole[(formatStart + 1)..].ToString();
        return value switch
        {
            null => "(null)",
            IFormattable formattable => formattable.ToString(format, CultureInfo.InvariantCulture),
            _ => TextOf(value)
        };
    }

    /// <summary>A value as invariant text; empty for null or for an object whose text is null.</summary>
    public static string TextOf(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
}
