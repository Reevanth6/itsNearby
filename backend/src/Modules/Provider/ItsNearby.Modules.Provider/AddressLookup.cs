using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>API-40.6a's body.</summary>
public sealed record GeocodeAddressRequest(string? Line1, string? Landmark, Guid? LocalityId, string? Pincode);

public sealed record GeocodedPointDto(double Lat, double Lon);

/// <summary>
/// API-40.6a's answer: where the address probably is, for the owner to confirm. It is a preview only: a save never
/// takes a geocoded point from the client, it geocodes the address itself (security review ST-051 S-2).
/// </summary>
/// <summary>API-40.6a's answer; <c>LookupsLeft</c> counts saves of a location too (ST-053 §33.8 M4).</summary>
public sealed record GeocodedAddressDto(GeocodedPointDto Point, double Confidence, string Source, int LookupsLeft);

/// <summary>An address to look up, checked: trimmed lines, a Bengaluru pincode and a locality id.</summary>
public sealed record AddressLookupQuery(string Line1, string? Landmark, Guid LocalityId, string Pincode)
{
    public string AddressText => Landmark is null ? Line1 : $"{Line1}, {Landmark}";
}

/// <summary>Security review ST-051 S-7: the body's bounds, as a private address's lines have them.</summary>
public static class AddressLookupRules
{
    public static Result<AddressLookupQuery> Check(GeocodeAddressRequest request)
    {
        const int maximum = BranchFieldRules.MaximumAddressLineLength;
        var line1 = BranchFieldRules.Blank(request.Line1);
        var landmark = BranchFieldRules.Blank(request.Landmark);
        if (line1 is null || line1.Length > maximum) return Fail($"line1 must be 1 to {maximum} characters.");
        if (landmark?.Length > maximum) return Fail($"landmark must be at most {maximum} characters.");
        if (BranchFieldRules.HasLineBreak(line1) || BranchFieldRules.HasLineBreak(landmark))
            return Fail("line1 and landmark must each be on one line.");
        var pincode = request.Pincode?.Trim();
        if (!BranchFieldRules.IsBengaluruPincode(pincode))
            return Fail("pincode must be a Bengaluru pincode (560xxx or 562xxx).");
        if (request.LocalityId is not { } localityId) return Fail("localityId is required.");
        return Result<AddressLookupQuery>.Ok(new AddressLookupQuery(line1, landmark, localityId, pincode!));
    }

    private static Result<AddressLookupQuery> Fail(string message) =>
        Result<AddressLookupQuery>.Fail(ProviderErrors.Validation(message));
}

/// <summary>
/// API-40.6a (ST-051 design §14). The permission check runs first, so a caller outside any branch-location flow
/// learns nothing from the body and reaches no geocoder (developer lesson from slice 1). The call counts in the same
/// daily row as branch saves. No connection is held while the geocoder answers (architect review ST-051 §11).
/// Neither the address nor the point is logged (ARC-09.1).
/// </summary>
public sealed class AddressLookup(IDbConnectionFactory database, ProviderScope scope, AddressGeocoder geocoder,
    ShopLocationOptions options)
{
    public async Task<Result<GeocodedAddressDto>> GeocodeAsync(Guid caller, GeocodeAddressRequest request,
        CancellationToken ct)
    {
        AddressLookupQuery query;
        LocalityForAddress? locality;
        await using (var connection = await database.OpenAsync(ct))
        {
            if (!await scope.MayLocateBranchesAsync(connection, caller, ct))
                return Result<GeocodedAddressDto>.Fail(ProviderErrors.AddressLookupNotAllowed);
            var checkedQuery = AddressLookupRules.Check(request);
            if (!checkedQuery.IsSuccess) return Result<GeocodedAddressDto>.Fail(checkedQuery.Error);
            query = checkedQuery.Value;
            locality = await AddressGeocoder.LocalityAsync(connection, query.LocalityId, ct);
        }
        if (locality is null)
            return Result<GeocodedAddressDto>.Fail(ProviderErrors.Validation("localityId names no locality."));
        var geocode = await geocoder.GeocodeAsync(
            new AddressToGeocode(caller, query.AddressText, locality, query.Pincode), ct);
        return await AnswerAsync(geocode, locality, ct);
    }

    // Design §14: no result gives the locality's centre at confidence 0 (the client asks for GPS); a result outside
    // the chosen locality is capped, as the save would flag it.
    private async Task<Result<GeocodedAddressDto>> AnswerAsync(AddressGeocode geocode, LocalityForAddress locality,
        CancellationToken ct)
    {
        if (geocode.IsOverLimit)
            return Result<GeocodedAddressDto>.Fail(
                ProviderErrors.GeocodeLimitReached(options.GeocodeRequestsPerUserPerDay));
        if (!geocode.IsAvailable) return Result<GeocodedAddressDto>.Fail(ProviderErrors.GeocoderUnavailable);
        if (geocode.Point is not { } point)
            return Answer(new GeoPoint(locality.Lat, locality.Lon), confidence: 0, geocode.CallsLeft);
        bool isInLocality;
        await using (var connection = await database.OpenAsync(ct))
            isInLocality = await LocationChecks.IsInLocalityAsync(connection, point, locality.Id, options, ct);
        return Answer(point,
            isInLocality ? geocode.Confidence : Math.Min(geocode.Confidence, options.OutsideLocalityConfidence),
            geocode.CallsLeft);
    }

    private static Result<GeocodedAddressDto> Answer(GeoPoint point, double confidence, int lookupsLeft) =>
        Result<GeocodedAddressDto>.Ok(new GeocodedAddressDto(new GeocodedPointDto(point.Lat, point.Lon), confidence,
            LocationSources.GeocodedAddress, lookupsLeft));
}
