using System.Buffers.Binary;

namespace ItsNearby.Modules.Media;

/// <summary>
/// Finds the TIFF block of a photo's EXIF (ST-052 slice 4, design §19, §26): a JPEG APP1 "Exif" segment before the
/// scan starts, or a PNG eXIf chunk. The bytes are the uploader's, so <see cref="TiffReader"/> checks every offset.
/// </summary>
internal static class ExifTiff
{
    private static readonly byte[] JpegExifHeader = "Exif\0\0"u8.ToArray();

    public static Range? OfJpeg(ReadOnlySpan<byte> file)
    {
        foreach (var segment in JpegSegments.Walk(file))
        {
            if (segment.Marker == JpegSegments.App1 && file[segment.Payload].StartsWith(JpegExifHeader))
                return new Range(segment.Payload.Start.Value + JpegExifHeader.Length, segment.Payload.End);
            if (segment.Marker == JpegSegments.StartOfScan) return null;
        }
        return null;
    }

    public static Range? OfPng(ReadOnlySpan<byte> file)
    {
        foreach (var chunk in PngChunks.Walk(file))
            if (chunk.Type == "eXIf") return chunk.Data;
        return null;
    }

    /// <summary>A reader over the block, or false when the block has no TIFF header.</summary>
    public static bool TryOpen(ReadOnlySpan<byte> tiff, out TiffReader reader)
    {
        reader = default;
        if (tiff.Length < 8) return false;
        if (tiff.StartsWith("II*\0"u8)) reader = new TiffReader(tiff, isLittleEndian: true);
        else if (tiff.StartsWith("MM\0*"u8)) reader = new TiffReader(tiff, isLittleEndian: false);
        else return false;
        return true;
    }
}

/// <summary>
/// Bounds-checked reads over a TIFF block: an out-of-range read gives null or 0, never throws, and at most
/// <see cref="MaxEntries"/> entries of an IFD are read. Offsets are never negative: they come from unsigned fields.
/// </summary>
internal readonly ref struct TiffReader(ReadOnlySpan<byte> tiff, bool isLittleEndian)
{
    private const int MaxEntries = 1000;

    private const ushort ShortType = 3, RationalType = 5;
    private const int IfdEntryBytes = 12;
    private readonly ReadOnlySpan<byte> _tiff = tiff;

    /// <summary>Where IFD0 starts, from the header.</summary>
    public long FirstIfdOffset => UInt32(4);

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

    /// <summary>The value of a tag that holds one SHORT, which sits in the entry itself; null otherwise.</summary>
    public ushort? Short(long ifdOffset, ushort tag) =>
        FindEntry(ifdOffset, tag) is { } entry && UInt16(entry + 2) == ShortType && UInt32(entry + 4) == 1
            ? UInt16(entry + 8)
            : null;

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
