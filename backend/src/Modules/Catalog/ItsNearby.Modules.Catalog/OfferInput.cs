using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// A field of a request body: absent, sent as <c>null</c> (which clears an optional field in a PATCH, design §9.3), or
/// sent with a value.
/// </summary>
public readonly record struct Field<T>(bool IsSet, T Value)
{
    public static Field<T> Sent(T value) => new(true, value);

    /// <summary>The value sent, else the current one.</summary>
    public T Or(T current) => IsSet ? Value : current;
}

/// <summary>
/// <c>newItem</c> of an <c>OfferUpsert</c> (API-50.4, design §9.1): what identifies the item. In a PATCH it is partial,
/// over the offer's current item (§9.4).
/// </summary>
public sealed record NewItemInput
{
    public Field<Guid?> CategoryId { get; init; }
    public Field<string?> Kind { get; init; }
    public Field<string?> Name { get; init; }
    public Field<string?> NameKn { get; init; }
    public Field<string?> Brand { get; init; }
    public Field<string?> Model { get; init; }
    public Field<string?> Gtin { get; init; }
    public Field<JsonElement?> Attributes { get; init; }
}

/// <summary>
/// An <c>OfferUpsert</c> body as sent (API-50.4, API-50.5; design §9.1, §9.3), before any rule is applied.
/// </summary>
public sealed record OfferInput
{
    public Field<Guid?> BranchId { get; init; }
    public Field<Guid?> CatalogItemId { get; init; }
    public NewItemInput? NewItem { get; init; }
    public Field<string?> TitleOverride { get; init; }
    public Field<string?> TitleOverrideKn { get; init; }
    public Field<string?> Description { get; init; }
    public Field<string?> DescriptionKn { get; init; }
    public Field<string?> Sku { get; init; }
    public Field<string?> PriceType { get; init; }
    public Field<decimal?> PriceAmount { get; init; }
    public Field<decimal?> PriceMaxAmount { get; init; }
    public Field<string?> PriceUnit { get; init; }
    public Field<string?> PriceUnitKn { get; init; }
    public Field<int?> PriceMinHours { get; init; }
    public Field<decimal?> MrpAmount { get; init; }
    public Field<string?> StockStatus { get; init; }
    public Field<int?> StockQuantity { get; init; }
    public Field<JsonElement?> Attributes { get; init; }
    public Field<JsonElement?> Batches { get; init; }
    public Field<DateTimeOffset?> ValidUntil { get; init; }
    public bool Publish { get; init; }

    /// <summary>
    /// Any price field sent states the price (design §4): it is confirmed and recorded in its history.
    /// </summary>
    public bool StatesPrice => PriceType.IsSet || PriceAmount.IsSet || PriceMaxAmount.IsSet || PriceUnit.IsSet
                               || PriceUnitKn.IsSet || PriceMinHours.IsSet || MrpAmount.IsSet;

    /// <summary>Either stock field sent states the stock (§5).</summary>
    public bool StatesStock => StockStatus.IsSet || StockQuantity.IsSet;

    /// <summary>A service's description, attributes or batches sent state its details (§7, owner Q7).</summary>
    public bool StatesServiceDetails => Description.IsSet || DescriptionKn.IsSet || Attributes.IsSet || Batches.IsSet
                                        || NewItem?.Attributes.IsSet == true;
}

/// <summary>
/// Reads an <c>OfferUpsert</c> body (design §9.1, §9.3). A value of the wrong JSON type is a field error, never a
/// guess; unknown fields are ignored, except those of later stories (<c>templateId</c>, <c>validFrom</c>, a non-empty
/// <c>mediaIds</c>), which are <c>not_available</c>, and, in a PATCH, <c>branchId</c> and <c>publish</c>, which are
/// <c>read_only</c>. Errors name the field and the code only (S-11).
/// </summary>
public static partial class OfferInputReader
{
    public static Result<OfferInput> ForCreate(JsonElement body) => Read(body, isCreate: true);

    public static Result<OfferInput> ForPatch(JsonElement body) => Read(body, isCreate: false);

    private static Result<OfferInput> Read(JsonElement body, bool isCreate)
    {
        if (body.ValueKind != JsonValueKind.Object)
            return Result<OfferInput>.Fail(CatalogErrors.Invalid([new FieldError("", FieldCodes.Invalid,
                "The body must be a JSON object.")]));
        var reader = new BodyReader(body);
        var input = new OfferInput
        {
            CatalogItemId = reader.Guid("catalogItemId"),
            NewItem = reader.Has("newItem") ? ReadNewItem(reader) : null,
            TitleOverride = reader.Text("titleOverride"),
            TitleOverrideKn = reader.Text("titleOverrideKn"),
            Description = reader.Text("description"),
            DescriptionKn = reader.Text("descriptionKn"),
            Sku = reader.Text("sku"),
            PriceType = reader.Text("priceType"),
            PriceAmount = reader.Decimal("priceAmount"),
            PriceMaxAmount = reader.Decimal("priceMaxAmount"),
            PriceUnit = reader.Text("priceUnit"),
            PriceUnitKn = reader.Text("priceUnitKn"),
            PriceMinHours = reader.Integer("priceMinHours"),
            MrpAmount = reader.Decimal("mrpAmount"),
            StockStatus = reader.Text("stockStatus"),
            StockQuantity = reader.Integer("stockQuantity"),
            Attributes = reader.Json("attributes", JsonValueKind.Object),
            Batches = reader.Json("batches", JsonValueKind.Array),
            ValidUntil = reader.Instant("validUntil")
        };
        input = isCreate
            ? input with { BranchId = reader.Guid("branchId"), Publish = reader.Flag("publish") }
            : RefuseReadOnly(reader, input);
        reader.RefuseLaterFields();
        return reader.Errors.Count == 0
            ? Result<OfferInput>.Ok(input)
            : Result<OfferInput>.Fail(CatalogErrors.Invalid(reader.Errors));
    }

    private static OfferInput RefuseReadOnly(BodyReader reader, OfferInput input)
    {
        foreach (var name in new[] { "branchId", "publish" }.Where(reader.Has))
            reader.Fail(name, FieldCodes.ReadOnly, "This field can't be changed here.");
        return input;
    }

    private static NewItemInput? ReadNewItem(BodyReader reader)
    {
        var element = reader.Element("newItem");
        if (element.ValueKind == JsonValueKind.Null) return null;
        if (element.ValueKind != JsonValueKind.Object)
        {
            reader.Fail("newItem", FieldCodes.Invalid, "newItem must be an object.");
            return null;
        }
        var item = reader.Nested(element, "newItem.");
        return new NewItemInput
        {
            CategoryId = item.Guid("categoryId"),
            Kind = item.Text("kind"),
            Name = item.Text("name"),
            NameKn = item.Text("nameKn"),
            Brand = item.Text("brand"),
            Model = item.Text("model"),
            Gtin = item.Text("gtin"),
            Attributes = item.Json("attributes", JsonValueKind.Object)
        };
    }

    /// <summary>One object's fields, read by name, with the errors shared by the whole body.</summary>
    private sealed class BodyReader(JsonElement body, string prefix = "", List<FieldError>? errors = null)
    {
        public List<FieldError> Errors { get; } = errors ?? [];

        public bool Has(string name) => body.TryGetProperty(name, out _);

        public JsonElement Element(string name) => body.GetProperty(name);

        public BodyReader Nested(JsonElement element, string nestedPrefix) => new(element, nestedPrefix, Errors);

        public void Fail(string name, string code, string message) =>
            Errors.Add(new FieldError(prefix + name, code, message));

        public Field<string?> Text(string name) =>
            Read<string?>(name, JsonValueKind.String, value => (true, value.GetString()));

        public Field<Guid?> Guid(string name) => Read<Guid?>(name, JsonValueKind.String,
            value => System.Guid.TryParse(value.GetString(), out var id) ? (true, id) : (false, null));

        public Field<decimal?> Decimal(string name) => Read<decimal?>(name, JsonValueKind.Number,
            value => value.TryGetDecimal(out var number) ? (true, number) : (false, null));

        public Field<int?> Integer(string name) => Read<int?>(name, JsonValueKind.Number,
            value => value.TryGetInt32(out var number) ? (true, number) : (false, null));

        public Field<JsonElement?> Json(string name, JsonValueKind kind) =>
            Read<JsonElement?>(name, kind, value => (true, value.Clone()));

        /// <summary>
        /// An instant with its offset or <c>Z</c>: a time without one would be read in the server's zone.
        /// </summary>
        public Field<DateTimeOffset?> Instant(string name) => Read<DateTimeOffset?>(name, JsonValueKind.String,
            value => OffsetRegex().IsMatch(value.GetString()!)
                     && DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture,
                         DateTimeStyles.None, out var instant)
                ? (true, instant.ToUniversalTime())
                : (false, null));

        public bool Flag(string name)
        {
            if (!body.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.False) return false;
            if (value.ValueKind == JsonValueKind.True) return true;
            Fail(name, FieldCodes.Invalid, "Expected true or false.");
            return false;
        }

        /// <summary>Fields of later stories (design §9.1): R2 templates and images, ST-061 scheduled starts.</summary>
        public void RefuseLaterFields()
        {
            foreach (var name in new[] { "templateId", "validFrom" })
                if (body.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null)
                    Fail(name, FieldCodes.NotAvailable, "Not available yet.");
            if (body.TryGetProperty("mediaIds", out var media) && media.ValueKind == JsonValueKind.Array
                && media.GetArrayLength() > 0)
                Fail("mediaIds", FieldCodes.NotAvailable, "Not available yet.");
        }

        // A value of the wrong type is reported with the field's name and no value (S-11).
        private Field<T> Read<T>(string name, JsonValueKind kind, Func<JsonElement, (bool IsRead, T Value)> read)
        {
            if (!body.TryGetProperty(name, out var value)) return default;
            if (value.ValueKind == JsonValueKind.Null) return Field<T>.Sent(default!);
            if (value.ValueKind == kind && read(value) is (true, var parsed)) return Field<T>.Sent(parsed);
            Fail(name, FieldCodes.Invalid, "This value is not valid here.");
            return default;
        }
    }

    [GeneratedRegex(@"(?:Z|[+-][0-9]{2}:[0-9]{2})\z", RegexOptions.IgnoreCase)]
    private static partial Regex OffsetRegex();
}
