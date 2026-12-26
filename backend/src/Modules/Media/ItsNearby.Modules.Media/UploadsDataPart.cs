using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Media;

/// <summary>
/// Media's part of a person's file (ID-05.3; ST-115 design §4): what they uploaded, by kind and date. The files are
/// not in it, and it says so (<c>DataFileNotes</c>); nor what the scan measured of a photo's place, a mark against
/// misuse.
/// </summary>
public sealed class UploadsDataPart : IPersonalDataPart
{
    public string Section => "uploads";

    public async Task<object> ReadAsync(PersonalDataReader reader, CancellationToken ct) =>
        await reader.ListAsync<UploadInFile>("uploads", """
            SELECT purpose, mime_type AS fileType, size_bytes AS sizeBytes, created_at AS uploadedAt,
                   deleted_at AS deletedAt
            FROM media.media_assets WHERE owner_user_id = @UserId ORDER BY created_at DESC, id DESC
            """, new { reader.UserId }, ct);

    private sealed record UploadInFile(string Purpose, string FileType, long SizeBytes, DateTime UploadedAt,
        DateTime? DeletedAt);
}
