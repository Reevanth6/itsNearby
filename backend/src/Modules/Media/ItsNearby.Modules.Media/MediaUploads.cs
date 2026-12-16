using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.Modules.Media;

/// <summary>
/// API-60.1 request; only CLAIM_EVIDENCE is accepted until the other purposes' stories land. <c>BusinessId</c>
/// names the business the evidence is for: the scan measures a storefront photo's geotag against it, and Provider
/// uses that band only for a claim on the same business (design §19).
/// </summary>
public sealed record CreateUploadRequest(string? Purpose, Guid? BusinessId, string? MimeType, long SizeBytes,
    bool RightsAttestation);

/// <summary>API-60.2 request: the SHA-256 of the uploaded file, as 64 hex digits.</summary>
public sealed record CompleteUploadRequest(string? Sha256, bool RequestAi);

public sealed record UploadTarget(Uri Url, string Method, IReadOnlyDictionary<string, string> Headers,
    DateTimeOffset ExpiresAt);

public sealed record CreatedUploadDto(Guid MediaId, UploadTarget Upload);

/// <summary>API-60.3 answer. Evidence has no variants and no AI suggestions, so both lists are empty.</summary>
public sealed record MediaAssetDto(Guid Id, string ProcessingStatus, string ModerationStatus, string? BlockReason,
    IReadOnlyList<object> Variants, IReadOnlyList<object> AiSuggestions);

public static class MediaPurposes
{
    public const string ClaimEvidence = "CLAIM_EVIDENCE";
}

public static class ProcessingStatuses
{
    public const string PendingUpload = "PENDING_UPLOAD";
    public const string Uploaded = "UPLOADED";
    public const string Blocked = "BLOCKED";
    public const string Ready = "READY";
    public const string Failed = "FAILED";
}

/// <summary>IMG-03.1 block reasons.</summary>
public static class BlockReasons
{
    public const string MalwareDetected = "malware_detected";
    public const string DecodeFailed = "decode_failed";
}

/// <summary>
/// Settings for uploads ("Media"). The values are provisional (05 §4, OD-11) and stay in configuration:
/// evidence files up to 10 MB (design §6), 20 uploads a day per user (security review ST-050 S-5), upload URLs valid
/// for 10 minutes, and uploads never completed are purged after 24 hours.
/// </summary>
public sealed class MediaOptions
{
    public const string Section = "Media";

    public long EvidenceMaxBytes { get; set; } = 10 * 1024 * 1024;
    public int DailyUploadsPerUser { get; set; } = 20;
    public int UploadUrlMinutes { get; set; } = 10;
    public int UnfinishedUploadHours { get; set; } = 24;

    /// <summary>
    /// Security review ST-050 S-11 (DEC-036): an evidence file no claim holds is deleted after 30 days.
    /// </summary>
    public int UnheldEvidenceDays { get; set; } = 30;

    /// <summary>
    /// ST-052 slice 4 (design §19, architect §20): the geotag bands' edges in metres, provisional: within 100 m of a
    /// storefront, within 1 km, or further.
    /// </summary>
    public int GeotagNearMetres { get; set; } = 100;

    public int GeotagFarMetres { get; set; } = 1000;

    public static MediaOptions From(IConfiguration configuration)
    {
        var options = new MediaOptions();
        configuration.GetSection(Section).Bind(options);
        if (options.EvidenceMaxBytes <= 0 || options.DailyUploadsPerUser <= 0 || options.UploadUrlMinutes <= 0
            || options.UnfinishedUploadHours <= 0 || options.UnheldEvidenceDays <= 0 || options.GeotagNearMetres <= 0)
            throw new InvalidOperationException($"Every {Section} setting must be greater than 0.");
        if (options.GeotagFarMetres <= options.GeotagNearMetres)
            throw new InvalidOperationException($"{Section}:GeotagFarMetres must be greater than GeotagNearMetres.");
        return options;
    }
}

/// <summary>Media errors (03 §4.2). Anything the caller may not see is the same 404 as anything missing.</summary>
public static class MediaErrors
{
    public static readonly Error NotFound = new(ErrorCodes.NotFound, "No such file.", StatusCodes.Status404NotFound);

    public static readonly Error UnsupportedType = new(ErrorCodes.UnsupportedMediaType,
        "Upload a PDF, JPEG or PNG file.", StatusCodes.Status415UnsupportedMediaType);

    public static readonly Error DailyLimit = new(ErrorCodes.RateLimited,
        "You have uploaded the most files allowed today. Try again tomorrow.", StatusCodes.Status429TooManyRequests);

    public static readonly Error NotUploaded = new(ErrorCodes.InvalidStateTransition,
        "The file has not been uploaded yet, or its upload link expired.", StatusCodes.Status422UnprocessableEntity);

    public static readonly Error SizeMismatch = new(ErrorCodes.ValidationFailed,
        "The uploaded file is not the size you declared. Upload it again.", StatusCodes.Status400BadRequest);

    public static Error TooLarge(long maxBytes) => new(ErrorCodes.PayloadTooLarge,
        $"The file is larger than {maxBytes / (1024 * 1024)} MB.", StatusCodes.Status413PayloadTooLarge);

    public static Error Validation(string message) =>
        new(ErrorCodes.ValidationFailed, message, StatusCodes.Status400BadRequest);
}

/// <summary>The file types each purpose takes, and their first bytes, checked before the scan (NFR-08).</summary>
public static class FileSignatures
{
    private static readonly Dictionary<string, byte[]> MagicBytesByMimeType = new(StringComparer.Ordinal)
    {
        ["application/pdf"] = "%PDF-"u8.ToArray(),
        ["image/jpeg"] = [0xFF, 0xD8, 0xFF],
        ["image/png"] = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]
    };

    public static bool IsEvidenceType(string mimeType) => MagicBytesByMimeType.ContainsKey(mimeType);

    public static bool Matches(string mimeType, ReadOnlySpan<byte> content) =>
        MagicBytesByMimeType.TryGetValue(mimeType, out var magicBytes) && content.StartsWith(magicBytes);
}
