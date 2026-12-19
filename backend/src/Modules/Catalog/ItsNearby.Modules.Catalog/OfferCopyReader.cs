using System.Text.Json;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// Reads an API-50.11 body (design §23.12 item 2): <c>fromBranchId</c> and <c>toBranchId</c>, two different uuids;
/// <c>offerIds</c>, 1 to <c>Catalog:MaxOffersPerCopy</c> uuids, distinct as parsed values, so two spellings of one id
/// are a duplicate (architect lesson "read a validation pattern for what it lets through"). Unknown fields are
/// ignored, as a create's are. Errors name the field and the code only (S-11).
/// </summary>
public static class OfferCopyReader
{
    public const string FromBranchId = "fromBranchId";
    public const string ToBranchId = "toBranchId";
    public const string OfferIds = "offerIds";

    /// <summary>A branch id of the body, for the first check, when it is there and is a uuid.</summary>
    public static Guid? BranchIdOf(JsonElement body, string name) =>
        body.ValueKind == JsonValueKind.Object && body.TryGetProperty(name, out var value) ? IdOf(value) : null;

    public static Result<OfferCopyRequest> Read(JsonElement body, int maxOffers)
    {
        if (body.ValueKind != JsonValueKind.Object)
            return Result<OfferCopyRequest>.Fail(CatalogErrors.Invalid([new FieldError("", FieldCodes.Invalid,
                "The body must be a JSON object.")]));
        var errors = new List<FieldError>();
        var from = BranchOf(body, FromBranchId, errors);
        var to = BranchOf(body, ToBranchId, errors);
        var offerIds = OfferIdsOf(body, maxOffers, errors);
        if (from is { } source && to is { } target && source == target)
            errors.Add(new FieldError(ToBranchId, FieldCodes.SameBranch, "Copy to another branch."));
        return errors.Count == 0
            ? Result<OfferCopyRequest>.Ok(new OfferCopyRequest(from!.Value, to!.Value, offerIds))
            : Result<OfferCopyRequest>.Fail(CatalogErrors.Invalid(errors));
    }

    private static Guid? BranchOf(JsonElement body, string name, List<FieldError> errors)
    {
        if (!body.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
        {
            errors.Add(new FieldError(name, FieldCodes.Required, "This field is required."));
            return null;
        }
        if (IdOf(value) is { } id) return id;
        errors.Add(new FieldError(name, FieldCodes.Invalid, "This value is not valid here."));
        return null;
    }

    private static List<Guid> OfferIdsOf(JsonElement body, int maxOffers, List<FieldError> errors)
    {
        var ids = new List<Guid>();
        if (!body.TryGetProperty(OfferIds, out var value) || value.ValueKind == JsonValueKind.Null
            || value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 0)
            errors.Add(new FieldError(OfferIds, FieldCodes.Required, "Name at least one offer."));
        else if (value.ValueKind != JsonValueKind.Array)
            errors.Add(new FieldError(OfferIds, FieldCodes.Invalid, "This value is not valid here."));
        else if (value.GetArrayLength() > maxOffers)
            errors.Add(new FieldError(OfferIds, FieldCodes.TooMany, $"Copy at most {maxOffers} offers at once."));
        else
            foreach (var (element, index) in value.EnumerateArray().Select((element, index) => (element, index)))
                ReadOfferId(element, $"{OfferIds}[{index}]", ids, errors);
        return ids;
    }

    private static void ReadOfferId(JsonElement element, string field, List<Guid> ids, List<FieldError> errors)
    {
        if (IdOf(element) is not { } id)
            errors.Add(new FieldError(field, FieldCodes.Invalid, "This value is not valid here."));
        else if (ids.Contains(id))
            errors.Add(new FieldError(field, FieldCodes.Duplicate, "This offer is named twice."));
        else
            ids.Add(id);
    }

    private static Guid? IdOf(JsonElement value) =>
        value.ValueKind == JsonValueKind.String && Guid.TryParse(value.GetString(), out var id) ? id : null;
}
