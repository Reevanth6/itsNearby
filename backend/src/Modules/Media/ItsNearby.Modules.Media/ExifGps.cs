namespace ItsNearby.Modules.Media;

/// <summary>A point in degrees, held only in memory while a scan measures it (security review ST-052 Q3).</summary>
public readonly record struct GpsPoint(double LatitudeDegrees, double LongitudeDegrees);

/// <summary>
/// Reads the GPS point a photo's EXIF block records (ST-052 slice 4, design §19): from a JPEG APP1 "Exif" segment or
/// a PNG eXIf chunk, the TIFF header, IFD0's GPS pointer, then latitude and longitude with their N/S and E/W refs.
/// The bytes are the uploader's: <see cref="TiffReader"/> checks every offset, and anything malformed means no
/// point, never an exception that would retry the scan.
/// </summary>
public static class ExifGps
{
    private const ushort GpsIfdPointerTag = 0x8825;
    private const ushort LatitudeRefTag = 1, LatitudeTag = 2, LongitudeRefTag = 3, LongitudeTag = 4;

    /// <summary>The point the file records, or null when it has none or it can't be read.</summary>
    public static GpsPoint? Read(string mimeType, ReadOnlySpan<byte> file) => mimeType switch
    {
        "image/jpeg" => ExifTiff.OfJpeg(file) is { } range ? FromTiff(file[range]) : null,
        "image/png" => ExifTiff.OfPng(file) is { } range ? FromTiff(file[range]) : null,
        _ => null
    };

    private static GpsPoint? FromTiff(ReadOnlySpan<byte> tiff)
    {
        if (!ExifTiff.TryOpen(tiff, out var reader)) return null;
        var gpsIfd = reader.FindEntry(reader.FirstIfdOffset, GpsIfdPointerTag);
        if (gpsIfd is not { } pointer) return null;
        var gpsIfdOffset = reader.UInt32(pointer + 8);

        var latitude = reader.Degrees(gpsIfdOffset, LatitudeTag, LatitudeRefTag, (byte)'S');
        var longitude = reader.Degrees(gpsIfdOffset, LongitudeTag, LongitudeRefTag, (byte)'W');
        if (latitude is not { } lat || longitude is not { } lon) return null;
        return Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180 ? new GpsPoint(lat, lon) : null;
    }
}
