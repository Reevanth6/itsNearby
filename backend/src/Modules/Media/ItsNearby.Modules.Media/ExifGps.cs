using System.Buffers.Binary;

namespace ItsNearby.Modules.Media;

/// <summary>A point in degrees, held only in memory while a scan measures it (security review ST-052 Q3).</summary>
public readonly record struct GpsPoint(double LatitudeDegrees, double LongitudeDegrees);

/// <summary>
/// Reads the GPS point a photo's EXIF block records (ST-052 slice 4, design §19): from a JPEG APP1 "Exif" segment or
/// a PNG eXIf chunk, the TIFF header, IFD0's GPS pointer, then latitude and longitude with their N/S and E/W refs.
/// The bytes are the uploader's: every offset is checked against the block, at most <see cref="MaxEntries"/> entries
/// of an IFD are read, and anything malformed means no point, never an exception that would retry the scan.
/// </summary>
public static class ExifGps
{
    public const int MaxEntries = 1000;

    private const ushort GpsIfdPointerTag = 0x8825;
    private const ushort LatitudeRefTag = 1, LatitudeTag = 2, LongitudeRefTag = 3, LongitudeTag = 4;
    private const ushort RationalType = 5;
    private const int IfdEntryBytes = 12;
    private static readonly byte[] JpegExifHeader = "Exif\0\0"u8.ToArray();

    /// <summary>The point the file records, or null when it has none or it can't be read.</summary>
    public static GpsPoint? Read(string mimeType, ReadOnlySpan<byte> file) => mimeType switch
    {
        "image/jpeg" => TiffOfJpeg(file) is { } range ? FromTiff(file[range]) : null,
        "image/png" => TiffOfPng(file) is { } range ? FromTiff(file[range]) : null,
        _ => null
    };

    private static Range? TiffOfJpeg(ReadOnlySpan<byte> file)
    {
        foreach (var segment in JpegSegments.Walk(file))
        {
            if (segment.Marker == JpegSegments.App1 && file[segment.Payload].StartsWith(JpegExifHeader))
                return new Range(segment.Payload.Start.Value + JpegExifHeader.Length, segment.Payload.End);
            if (segment.Marker == JpegSegments.StartOfScan) return null;
        }
        return null;
    }

    private static Range? TiffOfPng(ReadOnlySpan<byte> file)
    {
        foreach (var chunk in PngChunks.Walk(file))
            if (chunk.Type == "eXIf") return chunk.Data;
        return null;
    }

    private static GpsPoint? FromTiff(ReadOnlySpan<byte> tiff)
    {
        if (tiff.Length < 8) return null;
        bool isLittleEndian;
        if (tiff.StartsWith("II*\0"u8)) isLittleEndian = true;
        else if (tiff.StartsWith("MM\0*"u8)) isLittleEndian = false;
        else return null;

        var reader = new TiffReader(tiff, isLittleEndian);
        var gpsIfd = reader.FindEntry(reader.UInt32(4), GpsIfdPointerTag);
        if (gpsIfd is not { } pointer) return null;
        var gpsIfdOffset = reader.UInt32(pointer + 8);

        var latitude = reader.Degrees(gpsIfdOffset, LatitudeTag, LatitudeRefTag, (byte)'S');
        var longitude = reader.Degrees(gpsIfdOffset, LongitudeTag, LongitudeRefTag, (byte)'W');
        if (latitude is not { } lat || longitude is not { } lon) return null;
        return Math.Abs(lat) <= 90 && Math.Abs(lon) <= 180 ? new GpsPoint(lat, lon) : null;
    }

    /// <summary>
    /// Bounds-checked reads over a TIFF block: an out-of-range read gives null or 0, never throws. Offsets are never
    /// negative: they come from unsigned fields.
    /// </summary>
    private readonly ref struct TiffReader(ReadOnlySpan<byte> tiff, bool isLittleEndian)
    {
        private readonly ReadOnlySpan<byte> _tiff = tiff;

        public uint UInt32(long offset) => offset + 4 > _tiff.Length ? 0
            : isLittleEndian ? BinaryPrimitives.ReadUInt32LittleEndian(_tiff[(int)offset..])
            : BinaryPrimitives.ReadUInt32BigEndian(_tiff[(int)offset..]);

        /// <summary>
        /// Read only at an IFD's count or inside an entry, which <see cref="FindEntry"/> checks lie in the block.
        /// </summary>
        private ushort UInt16(long offset) => isLittleEndian
            ? BinaryPrimitives.ReadUInt16LittleEndian(_tiff[(int)offset..])
            : BinaryPrimitives.ReadUInt16BigEndian(_tiff[(int)offset..]);

        /// <summary>The offset of the entry with the tag in the IFD at ifdOffset, or null.</summary>
        public long? FindEntry(long ifdOffset, ushort tag)
        {
            if (ifdOffset < 8 || ifdOffset + 2 > _tiff.Length) return null;
            var entryCount = Math.Min((int)UInt16(ifdOffset), MaxEntries);
            for (var index = 0; index < entryCount; index++)
            {
                var entryOffset = ifdOffset + 2 + (long)index * IfdEntryBytes;
                if (entryOffset + IfdEntryBytes > _tiff.Length) return null;
                if (UInt16(entryOffset) == tag) return entryOffset;
            }
            return null;
        }

        /// <summary>Degrees, minutes and seconds as a signed angle; negative when the ref is S or W.</summary>
        public double? Degrees(long ifdOffset, ushort valueTag, ushort refTag, byte negativeRef)
        {
            if (FindEntry(ifdOffset, valueTag) is not { } entry || FindEntry(ifdOffset, refTag) is not { } reference)
                return null;
            if (UInt16(entry + 2) != RationalType || UInt32(entry + 4) != 3) return null;
            var valuesOffset = (long)UInt32(entry + 8);
            double total = 0;
            for (var part = 0; part < 3; part++)
            {
                var numerator = UInt32(valuesOffset + part * 8);
                var denominator = UInt32(valuesOffset + part * 8 + 4);
                if (denominator == 0) return null; // also what a read past the block gives
                total += (double)numerator / denominator / Math.Pow(60, part);
            }
            var isNegative = _tiff[(int)reference + 8] == negativeRef; // inside the entry FindEntry checked
            return isNegative ? -total : total;
        }
    }
}
