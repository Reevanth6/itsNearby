using System.Buffers.Binary;
using System.Text;

namespace ItsNearby.Modules.Media;

/// <summary>One JPEG marker segment: its marker, the whole segment, and the payload after the length.</summary>
public readonly record struct JpegSegment(byte Marker, Range Whole, Range Payload);

/// <summary>
/// Walks a JPEG's marker segments (ITU T.81 B.1), for <see cref="ExifGps"/> and <see cref="MetadataStripper"/>. A
/// start-of-scan segment's Whole runs to the end of its entropy-coded data, so the walk can keep or drop it whole.
/// The walk stops after EOI, and at the first thing that is not a well-formed segment: then
/// <see cref="EndsCleanly"/> says whether EOI was reached.
/// </summary>
public static class JpegSegments
{
    public const byte App0 = 0xE0, App1 = 0xE1, App2 = 0xE2, App14 = 0xEE;
    public const byte StartOfScan = 0xDA, EndOfImage = 0xD9;
    private const byte StartOfImage = 0xD8, Prefix = 0xFF;

    public static List<JpegSegment> Walk(ReadOnlySpan<byte> file) => Walk(file, out _);

    public static List<JpegSegment> Walk(ReadOnlySpan<byte> file, out bool endsCleanly)
    {
        var segments = new List<JpegSegment>();
        endsCleanly = false;
        if (file.Length < 4 || file[0] != Prefix || file[1] != StartOfImage) return segments;
        var position = 2;
        while (NextMarker(file, ref position) is { } marker)
        {
            var start = position - 2;
            if (marker == EndOfImage)
            {
                segments.Add(new JpegSegment(marker, start..position, position..position));
                endsCleanly = true;
                return segments;
            }
            if (position + 2 > file.Length) return segments;
            var length = BinaryPrimitives.ReadUInt16BigEndian(file[position..]);
            if (length < 2 || position + length > file.Length) return segments;
            var payload = (position + 2)..(position + length);
            position += length;
            if (marker == StartOfScan) position = EndOfEntropyData(file, position);
            segments.Add(new JpegSegment(marker, start..position, payload));
        }
        return segments;
    }

    /// <summary>The marker at position (fill bytes skipped), moving past it; null when there is none.</summary>
    private static byte? NextMarker(ReadOnlySpan<byte> file, ref int position)
    {
        if (position >= file.Length || file[position] != Prefix) return null;
        while (position < file.Length && file[position] == Prefix) position++;
        if (position >= file.Length || file[position] == 0) return null;
        return file[position++];
    }

    /// <summary>Where scan data ends: the next 0xFF that is not stuffing (FF00) or a restart (FFD0–D7).</summary>
    private static int EndOfEntropyData(ReadOnlySpan<byte> file, int position)
    {
        while (position + 1 < file.Length)
        {
            if (file[position] == Prefix && file[position + 1] != 0 && file[position + 1] is < 0xD0 or > 0xD7)
                return position;
            position++;
        }
        return file.Length;
    }
}

/// <summary>One PNG chunk: its four-letter type, the whole chunk (length, type, data, CRC) and its data.</summary>
public readonly record struct PngChunk(string Type, Range Whole, Range Data);

/// <summary>Walks a PNG's chunks (PNG spec 5.3); stops after IEND or at the first malformed chunk.</summary>
public static class PngChunks
{
    public static readonly byte[] Signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private const int FrameBytes = 12;

    public static List<PngChunk> Walk(ReadOnlySpan<byte> file) => Walk(file, out _);

    public static List<PngChunk> Walk(ReadOnlySpan<byte> file, out bool endsCleanly)
    {
        var chunks = new List<PngChunk>();
        endsCleanly = false;
        if (!file.StartsWith(Signature)) return chunks;
        var position = Signature.Length;
        while (position + FrameBytes <= file.Length)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(file[position..]);
            if (length > file.Length - position - FrameBytes) return chunks;
            var type = Encoding.ASCII.GetString(file.Slice(position + 4, 4));
            var end = position + FrameBytes + (int)length;
            chunks.Add(new PngChunk(type, position..end, (position + 8)..(end - 4)));
            position = end;
            if (type == "IEND")
            {
                endsCleanly = true;
                return chunks;
            }
        }
        return chunks;
    }
}
