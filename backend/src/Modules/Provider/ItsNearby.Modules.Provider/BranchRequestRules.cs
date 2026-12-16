using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// A storefront location to save: the address, how the point is found, and the phone's point when it is GPS (the
/// server geocodes an address-only location itself, security review ST-051 S-2).
/// </summary>
public sealed record PublicLocationPlan(string AddressText, string Source, GeoPoint? GpsPoint, int? AccuracyM);

/// <summary>
/// A checked create or patch. For a patch, <see cref="PublicLocation"/> and <see cref="PrivateAddress"/> are null when
/// they don't change.
/// </summary>
public sealed record BranchPlan(BranchTexts Texts, string LocationType, PublicLocationPlan? PublicLocation,
    PrivateAddressDto? PrivateAddress, Guid? LocalityId);

/// <summary>The branch as it is now, for a patch to merge onto.</summary>
public sealed record BranchBeforePatch(string Name, string? NameKn, string LocationType, string? AddressText,
    Guid? LocalityId, string? Pincode);

/// <summary>Checks API-40.6 and API-40.7 requests against 01 §4.4 and the location rules (design §5, §13).</summary>
public static class BranchRequestRules
{
    public static Result<BranchPlan> ForCreate(CreateBranchRequest request, ShopLocationOptions options)
    {
        if (request.BusinessId is null || request.Name is null || request.LocationType is null)
            return Fail("businessId, name and locationType are required.");
        if (!LocationTypes.All.Contains(request.LocationType))
            return Fail("locationType must be STOREFRONT, SERVICE_AREA_ONLY or HYBRID.");
        var texts = new BranchTexts(request.Name, request.NameKn, request.PublicLocation?.AddressText,
            request.Pincode);
        return PlanOf(new PlanInput(texts, request.LocationType, request.PublicLocation, request.PrivateAddress,
            request.LocalityId), isCreate: true, options);
    }

    public static Result<BranchPlan> ForUpdate(UpdateBranchRequest request, BranchBeforePatch current,
        ShopLocationOptions options)
    {
        if (request.LocationType is not null && request.LocationType != current.LocationType)
            return Fail("locationType can't change: add a new branch instead.");
        if (MovesWithoutLocation(request, current))
            return Fail("A new localityId or pincode needs publicLocation too, so the shop's point is checked again.");
        var texts = new BranchTexts(request.Name ?? current.Name, request.NameKn ?? current.NameKn,
            request.PublicLocation?.AddressText ?? current.AddressText, request.Pincode ?? current.Pincode);
        return PlanOf(new PlanInput(texts, current.LocationType, request.PublicLocation, request.PrivateAddress,
            request.LocalityId ?? current.LocalityId), isCreate: false, options);
    }

    // 01 §4.4: a shop's point is checked against its locality and address, so a new one is checked with them. Only a
    // valid pincode is a move: a blank or wrong one gets the pincode's own message from BranchFieldRules.Check.
    private static bool MovesWithoutLocation(UpdateBranchRequest request, BranchBeforePatch current) =>
        LocationTypes.HasPublicPoint(current.LocationType) && request.PublicLocation is null
        && (request.LocalityId is { } localityId && localityId != current.LocalityId
            || request.Pincode?.Trim() is { } pincode && BranchFieldRules.IsBengaluruPincode(pincode)
                && pincode != current.Pincode);

    private sealed record PlanInput(BranchTexts Texts, string LocationType, PublicLocationInput? PublicLocation,
        PrivateAddressInput? PrivateAddress, Guid? LocalityId);

    private static Result<BranchPlan> PlanOf(PlanInput input, bool isCreate, ShopLocationOptions options)
    {
        var texts = BranchFieldRules.Check(input.Texts);
        if (!texts.IsSuccess) return Result<BranchPlan>.Fail(texts.Error);
        return LocationTypes.HasPublicPoint(input.LocationType)
            ? StorefrontPlanOf(input with { Texts = texts.Value }, isCreate, options)
            : ServiceAreaPlanOf(input with { Texts = texts.Value }, isCreate);
    }

    private static Result<BranchPlan> StorefrontPlanOf(PlanInput input, bool isCreate, ShopLocationOptions options)
    {
        if (input.PrivateAddress is not null) return Fail("Only a service-area branch has a privateAddress.");
        if (input.LocalityId is null || input.Texts.Pincode is null)
            return Fail("A shop needs localityId and pincode.");
        if (input.PublicLocation is null)
            return isCreate ? Fail("A shop needs publicLocation.") : Plan(input, null, null);
        var location = PublicLocationOf(input.PublicLocation, input.Texts.AddressText, options);
        return location.IsSuccess ? Plan(input, location.Value, null) : Result<BranchPlan>.Fail(location.Error);
    }

    private static Result<BranchPlan> ServiceAreaPlanOf(PlanInput input, bool isCreate)
    {
        // LOC-05: nothing of a service-area provider's own place is public, the pincode included.
        if (input.PublicLocation is not null || input.Texts.Pincode is not null)
            return Result<BranchPlan>.Fail(ProviderErrors.PublicLocationNotAllowed);
        if (input.PrivateAddress is null)
            return isCreate ? Fail("A service-area branch needs privateAddress.") : Plan(input, null, null);
        var address = BranchFieldRules.Check(input.PrivateAddress);
        if (!address.IsSuccess) return Result<BranchPlan>.Fail(address.Error);
        if (input.LocalityId is null && address.Value.Lat is null)
            return Fail("A service-area branch needs localityId, or privateAddress.lat and lon to find it.");
        return Plan(input, null, address.Value);
    }

    private static Result<PublicLocationPlan> PublicLocationOf(PublicLocationInput location, string? addressText,
        ShopLocationOptions options)
    {
        if (addressText is null) return FailLocation("publicLocation.addressText is required.");
        var hasPoint = location.Lat is not null || location.Lon is not null || location.AccuracyM is not null;
        switch (location.Source)
        {
            case LocationSources.GeocodedAddress when hasPoint:
                return FailLocation("A GEOCODED_ADDRESS location sends the address only: the server finds the point.");
            case LocationSources.GeocodedAddress:
                return Result<PublicLocationPlan>.Ok(new PublicLocationPlan(addressText, location.Source, null, null));
            case LocationSources.OwnerGps:
                return GpsLocationOf(location, addressText, options);
            default:
                return FailLocation("publicLocation.source must be OWNER_GPS or GEOCODED_ADDRESS.");
        }
    }

    private static Result<PublicLocationPlan> GpsLocationOf(PublicLocationInput location, string addressText,
        ShopLocationOptions options)
    {
        if (location.Lat is not { } lat || location.Lon is not { } lon || location.AccuracyM is not { } accuracy
            || !BranchFieldRules.IsInRange(lat, lon) || accuracy < 0)
            return FailLocation("An OWNER_GPS location needs lat, lon and accuracyM, in range.");
        if (accuracy > options.MaxGpsAccuracyMeters)
            return Result<PublicLocationPlan>.Fail(ProviderErrors.LocationAccuracyTooLow(options.MaxGpsAccuracyMeters));
        return Result<PublicLocationPlan>.Ok(new PublicLocationPlan(addressText, LocationSources.OwnerGps,
            new GeoPoint(lat, lon), accuracy));
    }

    private static Result<BranchPlan> Plan(PlanInput input, PublicLocationPlan? location, PrivateAddressDto? address) =>
        Result<BranchPlan>.Ok(new BranchPlan(input.Texts, input.LocationType, location, address, input.LocalityId));

    private static Result<BranchPlan> Fail(string message) =>
        Result<BranchPlan>.Fail(ProviderErrors.Validation(message));

    private static Result<PublicLocationPlan> FailLocation(string message) =>
        Result<PublicLocationPlan>.Fail(ProviderErrors.Validation(message));
}
