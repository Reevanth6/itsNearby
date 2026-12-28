using System.Text.RegularExpressions;
using ItsNearby.SharedKernel;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.Modules.Provider;

/// <summary>The branch location types (01 §4.4, 03 §2 <c>branches.location_type</c>).</summary>
public static class LocationTypes
{
    public const string Storefront = "STOREFRONT";
    public const string ServiceAreaOnly = "SERVICE_AREA_ONLY";
    public const string Hybrid = "HYBRID";

    public static readonly IReadOnlySet<string> All = new HashSet<string> { Storefront, ServiceAreaOnly, Hybrid };

    /// <summary>A storefront or hybrid branch shows its shop's point and address.</summary>
    public static bool HasPublicPoint(string locationType) => locationType != ServiceAreaOnly;
}

/// <summary>How a public point was found (01 §4.4, ADR-13.1).</summary>
public static class LocationSources
{
    public const string OwnerGps = "OWNER_GPS";
    public const string GeocodedAddress = "GEOCODED_ADDRESS";
}

/// <summary>Why a location waits for staff (design §13; security review ST-051 S-1, S-2).</summary>
public static class LocationReviewReasons
{
    public const string MovedFar = "MOVED_FAR";
    public const string GpsFarFromAddress = "GPS_FAR_FROM_ADDRESS";
    public const string GpsUnchecked = "GPS_UNCHECKED";
    public const string ChangeLimit = "CHANGE_LIMIT";
}

/// <summary>
/// A storefront's location as the owner gives it. With <c>OWNER_GPS</c> the phone's point and accuracy; with
/// <c>GEOCODED_ADDRESS</c> no point: the server geocodes the address itself (security review ST-051 S-2).
/// </summary>
public sealed record PublicLocationInput(string? AddressText, string? Source, double? Lat, double? Lon,
    int? AccuracyM);

/// <summary>A service-area provider's own address (01 §4.4): encrypted, never public (LOC-05, DB-02.1).</summary>
public sealed record PrivateAddressInput(string? Line1, string? Line2, string? Landmark, string? Pincode, double? Lat,
    double? Lon);

/// <summary>API-40.6: a new DRAFT branch of a business.</summary>
public sealed record CreateBranchRequest(
    Guid? BusinessId,
    string? Name,
    string? NameKn,
    string? LocationType,
    PublicLocationInput? PublicLocation,
    PrivateAddressInput? PrivateAddress,
    Guid? LocalityId,
    string? Pincode);

/// <summary>
/// API-40.7 PATCH: only the fields given change. The location type can't change: a shop that starts or stops
/// showing its address is a new branch (design §13).
/// </summary>
public sealed record UpdateBranchRequest(
    string? Name,
    string? NameKn,
    string? LocationType,
    PublicLocationInput? PublicLocation,
    PrivateAddressInput? PrivateAddress,
    Guid? LocalityId,
    string? Pincode);

public sealed record LocationDto(double Lat, double Lon, string? AddressText);

/// <summary>
/// A location waiting for staff (design §13, §31; architect F10): the point, its address text, and the locality,
/// pincode and source that wait with it. The branch's public fields stay as they were until staff decide.
/// </summary>
public sealed record PendingLocationDto(double Lat, double Lon, string? AddressText, Guid? LocalityId,
    string? Pincode, string? Source);

/// <summary>
/// A location staff must check first, and why (design §13). <see cref="Pending"/> is null for a draft, whose flagged
/// point is its public one.
/// </summary>
public sealed record LocationReviewDto(string Reason, PendingLocationDto? Pending);

public sealed record PrivateAddressDto(string Line1, string? Line2, string? Landmark, string Pincode, double? Lat,
    double? Lon);

/// <summary>
/// API-40.6/40.7: a branch as the people who run it see it, with its areas and contacts (design §15.1).
/// <see cref="PrivateAddress"/> only for those who may edit the branch (security review ST-051 S-3);
/// <see cref="IsLocationApproximate"/> until the owner confirms by GPS. The hours, the special hours from today and
/// the live status are what the ST-053 editors start from (design §14, architect F8); <see cref="LiveStatusTag"/> is
/// the precondition a queued live-status change sends back (ST-054 design §9.2 item 2).
/// </summary>
public sealed record ProviderBranchDto(
    Guid Id,
    Guid BusinessId,
    string Name,
    string? NameKn,
    string LocationType,
    string Status,
    LocationDto? PublicLocation,
    Guid? LocalityId,
    string? Pincode,
    string? LocationSource,
    int? LocationAccuracyM,
    DateTimeOffset? LocationConfirmedAt,
    bool IsLocationApproximate,
    LocationReviewDto? LocationReview,
    PrivateAddressDto? PrivateAddress,
    IReadOnlyList<ServiceAreaDto> ServiceAreas,
    IReadOnlyList<BranchContactDto> Contacts,
    IReadOnlyList<RegularHoursDto> RegularHours,
    IReadOnlyList<ProviderSpecialHoursDto> SpecialHours,
    BranchLiveStatusDto? LiveStatus,
    string LiveStatusTag,
    int Version,
    LocalityNameDto? Locality = null);

/// <summary>A locality by id with its names, so the editor can show a saved choice (ST-053 §33.8 M2).</summary>
public sealed record LocalityNameDto(Guid Id, string Name, string? NameKn);

/// <summary>The 01 §4.4 shop-location limits ("ShopLocation"), provisional, with the branch limit (OD-12).</summary>
public sealed class ShopLocationOptions
{
    public const string Section = "ShopLocation";

    /// <summary>01 §4.4: a GPS fix worse than this is refused, and the phone tries again.</summary>
    public int MaxGpsAccuracyMeters { get; set; } = 100;

    /// <summary>01 §4.4, security S-1: a GPS point this far from its address, or a shop moved as far.</summary>
    public int AddressMismatchReviewMeters { get; set; } = 300;

    /// <summary>01 §4.4: location changes a branch may make in 30 days before staff check the next.</summary>
    public int BranchLocationChangesPer30Days { get; set; } = 3;

    public int GeocodeRequestsPerUserPerDay { get; set; } = 20;

    /// <summary>
    /// Design §14: the most confidence an address preview gets when the geocoder's point lies outside the chosen
    /// locality, so the owner is asked to check it or use GPS.
    /// </summary>
    public double OutsideLocalityConfidence { get; set; } = 0.3;

    /// <summary>
    /// PROV-04.2, ENT-01 (DEC-072 item 2): free branches per business, archived ones not counted. Keep it under the
    /// worker's <c>Search:Indexing:MaxDocumentsPerEvent</c> (200): a <c>ProviderVerified</c> delivery rewrites every
    /// public branch's search document at once, and fails every retry above that (ST-051 design §20).
    /// </summary>
    public int MaxBranchesPerBusiness { get; set; } = 5;

    public static ShopLocationOptions From(IConfiguration configuration)
    {
        var options = new ShopLocationOptions();
        configuration.GetSection(Section).Bind(options);
        if (options.MaxGpsAccuracyMeters <= 0 || options.AddressMismatchReviewMeters <= 0
            || options.BranchLocationChangesPer30Days <= 0 || options.GeocodeRequestsPerUserPerDay <= 0
            || options.MaxBranchesPerBusiness <= 0)
            throw new InvalidOperationException($"Every {Section} limit must be greater than 0.");
        if (options.OutsideLocalityConfidence is < 0 or > 1)
            throw new InvalidOperationException($"{Section}:OutsideLocalityConfidence must be between 0 and 1.");
        return options;
    }
}

/// <summary>The checked text fields of a branch (01 §4.4, DEC-032, security review ST-051 S-6).</summary>
public sealed record BranchTexts(string Name, string? NameKn, string? AddressText, string? Pincode);

/// <summary>Checks a branch's text fields against 01 §4.4 and DEC-032.</summary>
public static partial class BranchFieldRules
{
    public const int MaximumNameLength = 120;
    public const int MaximumAddressLength = 300;
    public const int MaximumAddressLineLength = 120;

    /// <summary>01 §4.4 PROVISIONAL: Bengaluru's pincodes are 560xxx and 562xxx.</summary>
    [GeneratedRegex("^56[02][0-9]{3}$")]
    private static partial Regex BengaluruPincode();

    public static bool IsBengaluruPincode(string? pincode) =>
        pincode is not null && BengaluruPincode().IsMatch(pincode);

    /// <summary>The trimmed fields, or the first problem found.</summary>
    public static Result<BranchTexts> Check(BranchTexts texts)
    {
        var name = texts.Name.Trim();
        if (name.Length is < 2 or > MaximumNameLength)
            return Fail($"name must be 2 to {MaximumNameLength} characters.");
        if (texts.NameKn?.Trim().Length > MaximumNameLength)
            return Fail($"nameKn must be at most {MaximumNameLength} characters.");
        if (texts.AddressText?.Trim().Length > MaximumAddressLength)
            return Fail($"publicLocation.addressText must be at most {MaximumAddressLength} characters.");
        (string Field, string? Text)[] publicTexts =
            [("name", texts.Name), ("nameKn", texts.NameKn), ("publicLocation.addressText", texts.AddressText)];
        if (publicTexts.FirstOrDefault(text => !IsOneVisibleLine(text.Text)) is { Field: { } hidden })
            return Result<BranchTexts>.Fail(ProviderErrors.FieldValidation(hidden, ProviderFieldCodes.Invalid,
                "Names and the address must be on one line, without hidden characters."));
        if (texts.Pincode is not null && !IsBengaluruPincode(texts.Pincode.Trim()))
            return Fail("pincode must be a Bengaluru pincode (560xxx or 562xxx).");

        if (publicTexts.FirstOrDefault(text => ContactText.HasContactDetails(text.Text)) is { Field: { } field })
            return Result<BranchTexts>.Fail(ProviderErrors.ContactDetails(field));
        return Result<BranchTexts>.Ok(new BranchTexts(name, Blank(texts.NameKn), Blank(texts.AddressText),
            Blank(texts.Pincode)));
    }

    /// <summary>A private address's own checks: a first line and a Bengaluru pincode.</summary>
    public static Result<PrivateAddressDto> Check(PrivateAddressInput address)
    {
        var line1 = Blank(address.Line1);
        if (line1 is null || line1.Length > MaximumAddressLineLength)
            return Result<PrivateAddressDto>.Fail(ProviderErrors.Validation(
                $"privateAddress.line1 must be 1 to {MaximumAddressLineLength} characters."));
        if (new[] { address.Line2, address.Landmark }.Any(line => line?.Trim().Length > MaximumAddressLineLength))
            return Result<PrivateAddressDto>.Fail(ProviderErrors.Validation(
                $"privateAddress lines must be at most {MaximumAddressLineLength} characters."));
        if (!IsBengaluruPincode(address.Pincode?.Trim()))
            return Result<PrivateAddressDto>.Fail(ProviderErrors.Validation(
                "privateAddress.pincode must be a Bengaluru pincode (560xxx or 562xxx)."));
        if (address.Lat.HasValue != address.Lon.HasValue || !IsInRange(address.Lat, address.Lon))
            return Result<PrivateAddressDto>.Fail(ProviderErrors.Validation(
                "privateAddress.lat and lon must be given together and in range."));
        return Result<PrivateAddressDto>.Ok(new PrivateAddressDto(line1, Blank(address.Line2),
            Blank(address.Landmark), address.Pincode!.Trim(), address.Lat, address.Lon));
    }

    public static bool IsInRange(double? lat, double? lon) => lat is null or (>= -90 and <= 90)
        && lon is null or (>= -180 and <= 180);

    /// <summary>
    /// One line, as a line break would hide text past what a reviewer reads, and no character that changes how the
    /// text or the words beside it read without showing itself (<see cref="VisibleText"/>).
    /// </summary>
    internal static bool IsOneVisibleLine(string? text) => text is null || VisibleText.IsAllowed(text);

    internal static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    private static Result<BranchTexts> Fail(string message) =>
        Result<BranchTexts>.Fail(ProviderErrors.Validation(message));
}
