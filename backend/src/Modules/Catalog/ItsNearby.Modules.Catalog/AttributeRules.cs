using System.Text.Json;
using System.Text.Json.Nodes;
using ItsNearby.Modules.Taxonomy.Contracts;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// Whose attributes are checked: the item's (identity ones only) or the offer's (the rest), design §9.4.
/// </summary>
public enum AttributeOwner
{
    Item,
    Offer
}

/// <summary>
/// Attributes against the category's effective definitions (design §9.1, §9.4; security review S-3): at most
/// <see cref="MaxKeys"/> keys, each a defined key of the category (unknown → <c>unknown_attribute</c>); identity
/// attributes on the item, the others on the offer; ENUM values are the defined codes, NUMBER and UNIT_NUMBER numbers
/// up to the amount ceiling with two decimals, BOOLEAN true or false, and TEXT at most <see cref="MaxTextLength"/>
/// characters with no phone, email or link.
/// </summary>
public static class AttributeRules
{
    public const int MaxKeys = 30;
    public const int MaxTextLength = 100;

    /// <summary>The attributes as stored (texts normalised), with their errors recorded.</summary>
    public static JsonObject Check(JsonElement? attributes, AttributeOwner owner, CategoryRules rules,
        FieldCheck check)
    {
        var field = owner == AttributeOwner.Item ? "newItem.attributes" : "attributes";
        var stored = new JsonObject();
        if (attributes is not { } values) return stored;
        if (values.EnumerateObject().Count() > MaxKeys)
        {
            check.Fail(field, FieldCodes.TooMany);
            return stored;
        }
        var definitions = rules.Attributes.ToDictionary(attribute => attribute.Key, StringComparer.Ordinal);
        foreach (var property in values.EnumerateObject().OrderBy(property => property.Name, StringComparer.Ordinal))
        {
            // Only a defined key, a name the category chose, is named back; an unknown one is caller text and is
            // never echoed (security review ST-060 C-3, S-11).
            var definition = definitions.GetValueOrDefault(property.Name);
            var name = definition is null ? field : $"{field}.{property.Name}";
            if (CodeOfPlace(definition, owner) is { } placeCode)
                check.Fail(name, placeCode);
            else if (ValueOf(property.Value, definition!, name, check) is { } value)
                stored[property.Name] = value;
        }
        return stored;
    }

    /// <summary>Every required attribute is on the item or the offer (08 §2).</summary>
    public static void CheckRequired(JsonObject itemAttributes, JsonObject offerAttributes, CategoryRules rules,
        FieldCheck check)
    {
        foreach (var required in rules.Attributes.Where(attribute => attribute.IsRequired))
        {
            if (!itemAttributes.ContainsKey(required.Key) && !offerAttributes.ContainsKey(required.Key))
                check.Fail($"{(required.IsIdentity ? "newItem.attributes" : "attributes")}.{required.Key}",
                    FieldCodes.Required);
        }
    }

    private static string? CodeOfPlace(AttributeRule? definition, AttributeOwner owner) => definition switch
    {
        null => FieldCodes.UnknownAttribute,
        { IsIdentity: false } when owner == AttributeOwner.Item => FieldCodes.NotIdentityAttribute,
        { IsIdentity: true } when owner == AttributeOwner.Offer => FieldCodes.IdentityAttribute,
        _ => null
    };

    private static JsonNode? ValueOf(JsonElement value, AttributeRule definition, string name, FieldCheck check)
    {
        if (definition.DataType == AttributeDataTypes.Text && value.ValueKind == JsonValueKind.String)
            return TextOf(value, name, check);
        JsonNode? stored = definition.DataType switch
        {
            AttributeDataTypes.Enum when value.ValueKind == JsonValueKind.String
                                         && definition.EnumValues?.Contains(value.GetString()) == true =>
                JsonValue.Create(value.GetString()),
            AttributeDataTypes.Number or AttributeDataTypes.UnitNumber
                when value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var number)
                     && IsPlainNumber(number) =>
                JsonValue.Create(number),
            AttributeDataTypes.Boolean when value.ValueKind is JsonValueKind.True or JsonValueKind.False =>
                JsonValue.Create(value.GetBoolean()),
            _ => null
        };
        if (stored is null) check.Fail(name, FieldCodes.Invalid);
        return stored;
    }

    /// <summary>
    /// A number an attribute can mean (a sweep, a length), with at most two decimals and below the amount ceiling
    /// (<see cref="OfferFieldRules.MaxAmount"/>): a ten-digit phone number is not one (security review ST-060 C-2).
    /// </summary>
    private static bool IsPlainNumber(decimal number) =>
        Math.Abs(number) <= OfferFieldRules.MaxAmount && decimal.Round(number, 2) == number;

    /// <summary>A TEXT value is public free text (S-3): normalised, bounded, and checked as the titles are.</summary>
    private static JsonValue? TextOf(JsonElement value, string name, FieldCheck check)
    {
        var normalised = check.Text(Field<string?>.Sent(value.GetString()), new TextRule(name, 1, MaxTextLength));
        return check.Errors.Any(error => error.Field == name) ? null : JsonValue.Create(normalised.Value);
    }
}
