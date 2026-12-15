using System.Globalization;
using Dapper;
using ItsNearby.Adapters;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Npgsql;

namespace ItsNearby.Modules.Media;

/// <summary>
/// Signed uploads of claim evidence (API-60.1–60.3, IMG-03, SM-07). The file goes straight to object storage under
/// evidence/, never through the API; complete checks it arrived at the declared size and queues the scan.
/// </summary>
public sealed class MediaUploadService(IDbConnectionFactory database, IObjectStorage storage, JobScheduler jobs,
    IIdGenerator ids, IClock clock, MediaOptions options)
{
    /// <summary>The uploads of one user: serialises the count against the daily limit.</summary>
    public const int UserUploadsLock = 50_101;

    public async Task<Result<CreatedUploadDto>> CreateAsync(Guid caller, CreateUploadRequest request,
        CancellationToken ct)
    {
        if (ValidationErrorOf(request) is { } error) return Result<CreatedUploadDto>.Fail(error);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition(
            "SELECT pg_advisory_xact_lock(@lockKind, hashtext(@caller::text))",
            new { lockKind = UserUploadsLock, caller }, transaction, cancellationToken: ct));
        var now = clock.UtcNow;
        var uploadsToday = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT count(*) FROM media.media_assets WHERE owner_user_id = @caller AND created_at > @since
            """, new { caller, since = now.AddDays(-1).UtcDateTime }, transaction, cancellationToken: ct));
        if (uploadsToday >= options.DailyUploadsPerUser) return Result<CreatedUploadDto>.Fail(MediaErrors.DailyLimit);

        var mediaId = ids.NewId();
        var objectKey = string.Create(CultureInfo.InvariantCulture, $"evidence/{caller:N}/{mediaId:N}");
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO media.media_assets (id, owner_type, owner_user_id, subject_business_id, purpose,
              original_object_key, bucket, mime_type, size_bytes, rights, rights_attested_by, rights_attested_at,
              moderation_status, created_at, updated_at)
            VALUES (@mediaId, 'USER', @caller, @subjectBusinessId, @purpose, @objectKey, 'EVIDENCE', @mimeType,
              @sizeBytes, 'OWNER_ATTESTED', @caller, @now, 'NOT_REQUIRED', @now, @now)
            """, new
        {
            mediaId, caller, subjectBusinessId = request.BusinessId, purpose = MediaPurposes.ClaimEvidence, objectKey,
            mimeType = request.MimeType,
            sizeBytes = request.SizeBytes, now = now.UtcDateTime
        }, transaction, cancellationToken: ct));
        await transaction.CommitAsync(ct);
        // Signed after the commit, so no storage call holds the user's lock. Should it fail, the row stays
        // PENDING_UPLOAD and the hourly purge removes it.
        var upload = await storage.CreateSignedUploadAsync(objectKey, request.MimeType!,
            TimeSpan.FromMinutes(options.UploadUrlMinutes), ct);
        return Result<CreatedUploadDto>.Ok(new CreatedUploadDto(mediaId,
            new UploadTarget(upload.UploadUrl, "PUT", upload.Headers, upload.ExpiresAt)));
    }

    public async Task<Result<MediaAssetDto>> CompleteAsync(Guid caller, Guid mediaId, CompleteUploadRequest request,
        CancellationToken ct)
    {
        if (HashOf(request.Sha256) is not { } sha256)
            return Result<MediaAssetDto>.Fail(MediaErrors.Validation("sha256 must be 64 hexadecimal digits."));

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var asset = await FindOwnedAsync(connection, transaction, caller, mediaId, forUpdate: true, ct);
        if (asset is null) return Result<MediaAssetDto>.Fail(MediaErrors.NotFound);
        // A repeated complete changes nothing: the file is already queued or scanned.
        if (asset.ProcessingStatus != ProcessingStatuses.PendingUpload) return Result<MediaAssetDto>.Ok(asset.ToDto());

        var stored = await storage.GetInfoAsync(asset.OriginalObjectKey, ct);
        if (stored is null) return Result<MediaAssetDto>.Fail(MediaErrors.NotUploaded);
        // The signed URL does not bind the size, so it is checked here (design §6).
        if (stored.SizeBytes != asset.SizeBytes) return Result<MediaAssetDto>.Fail(MediaErrors.SizeMismatch);

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE media.media_assets
            SET processing_status = 'UPLOADED', content_sha256 = @sha256, updated_at = @now, version = version + 1
            WHERE id = @mediaId
            """, new { mediaId, sha256, now = clock.UtcNow.UtcDateTime }, transaction, cancellationToken: ct));
        await jobs.EnqueueAsync(connection, transaction, new NewJob(MediaScanJob.JobTypeName,
            new MediaScanPayload(mediaId), DedupKey: $"{MediaScanJob.JobTypeName}:{mediaId}"), ct);
        await transaction.CommitAsync(ct);
        return Result<MediaAssetDto>.Ok((asset with { ProcessingStatus = ProcessingStatuses.Uploaded }).ToDto());
    }

    public async Task<Result<MediaAssetDto>> GetAsync(Guid caller, Guid mediaId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var asset = await FindOwnedAsync(connection, null, caller, mediaId, forUpdate: false, ct);
        return asset is null
            ? Result<MediaAssetDto>.Fail(MediaErrors.NotFound)
            : Result<MediaAssetDto>.Ok(asset.ToDto());
    }

    private Error? ValidationErrorOf(CreateUploadRequest request)
    {
        if (request.Purpose != MediaPurposes.ClaimEvidence)
            return MediaErrors.Validation("purpose must be CLAIM_EVIDENCE.");
        if (request.MimeType is not { } mimeType || !FileSignatures.IsEvidenceType(mimeType))
            return MediaErrors.UnsupportedType;
        // The row records the uploader's attestation (rights OWNER_ATTESTED), so it must have been given.
        if (!request.RightsAttestation)
            return MediaErrors.Validation("rightsAttestation must be true: confirm the file is yours to share.");
        if (request.SizeBytes <= 0) return MediaErrors.Validation("sizeBytes must be greater than 0.");
        return request.SizeBytes > options.EvidenceMaxBytes ? MediaErrors.TooLarge(options.EvidenceMaxBytes) : null;
    }

    private static byte[]? HashOf(string? sha256Hex)
    {
        if (sha256Hex is not { Length: 64 }) return null;
        try
        {
            return Convert.FromHexString(sha256Hex);
        }
        catch (FormatException)
        {
            return null;
        }
    }

    private static Task<MediaAssetRow?> FindOwnedAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        Guid caller, Guid mediaId, bool forUpdate, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<MediaAssetRow>(new CommandDefinition($"""
            SELECT id, original_object_key AS OriginalObjectKey, mime_type AS MimeType, size_bytes AS SizeBytes,
                   processing_status AS ProcessingStatus, moderation_status AS ModerationStatus,
                   block_reason AS BlockReason
            FROM media.media_assets
            WHERE id = @mediaId AND owner_user_id = @caller AND deleted_at IS NULL
            {(forUpdate ? "FOR UPDATE" : "")}
            """, new { mediaId, caller }, transaction, cancellationToken: ct));
}

internal sealed record MediaAssetRow
{
    public Guid Id { get; init; }
    public string OriginalObjectKey { get; init; } = "";
    public string MimeType { get; init; } = "";
    public long SizeBytes { get; init; }
    public string ProcessingStatus { get; init; } = "";
    public string ModerationStatus { get; init; } = "";
    public string? BlockReason { get; init; }

    public MediaAssetDto ToDto() => new(Id, ProcessingStatus, ModerationStatus, BlockReason, [], []);
}
