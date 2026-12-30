using ItsNearby.Adapters;

namespace ItsNearby.Modules.Media;

/// <summary>
/// The two objects a file can have in storage: the upload, at the key its uploader was given a URL for, and the copy
/// its scan makes. The row names the copy only once the file is READY, so whoever deletes a file deletes both: a scan
/// that never ended left a copy that no row named, with the photo's location still in it (BUG-078).
/// </summary>
internal static class StoredObjectKeys
{
    private const string ScannedPrefix = "scanned/";

    /// <summary>The scan's copy of an upload: a key no client is ever given a URL for.</summary>
    public static string ScannedKeyOf(string uploadKey) => ScannedPrefix + uploadKey;

    /// <summary>The upload's key, from whichever of the two the row names.</summary>
    public static string UploadKeyOf(string objectKey) =>
        objectKey.StartsWith(ScannedPrefix, StringComparison.Ordinal) ? objectKey[ScannedPrefix.Length..] : objectKey;

    /// <summary>
    /// Deletes both objects; a missing one is no error, so a retry is harmless. The upload goes first: from then on a
    /// scan that starts finds nothing to copy.
    /// </summary>
    public static async Task DeleteFileAsync(this IObjectStorage storage, string objectKey, CancellationToken ct)
    {
        var uploadKey = UploadKeyOf(objectKey);
        await storage.DeleteAsync(uploadKey, ct);
        await storage.DeleteAsync(ScannedKeyOf(uploadKey), ct);
    }
}
