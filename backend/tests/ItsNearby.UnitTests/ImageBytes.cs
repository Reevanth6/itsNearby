using System.Buffers.Binary;
using System.Text;

namespace ItsNearby.UnitTests;

/// <summary>
/// Well-formed JPEG and PNG bytes for tests of the EXIF reader, the metadata strip and the scan (ST-052 slice 4),
/// with the segments and chunks a phone writes. The image data is filler: nothing here decodes pixels.
/// </summary>
public static class ImageBytes
{
    public static readonly byte[] JpegScanData = [0x12, 0xFF, 0x00, 0x34, 0xFF, 0xD3, 0x56];

    /// <summary>A JPEG: SOI, APP0 JFIF, the extra segments given, DQT, SOF0, SOS with scan data, EOI.</summary>
    public static byte[] Jpeg(params byte[][] extraSegments)
    {
        var bytes = new List<byte> { 0xFF, 0xD8 };
        bytes.AddRange(Segment(0xE0, "JFIF\0"u8.ToArray(), [1, 1, 0, 0, 1, 0, 1, 0, 0]));
        foreach (var segment in extraSegments) bytes.AddRange(segment);
        bytes.AddRange(Segment(0xDB, [0, .. new byte[64]]));
        bytes.AddRange(Segment(0xC0, [8, 0, 1, 0, 1, 1, 1, 0x11, 0]));
        bytes.AddRange(Segment(0xDA, [1, 1, 0, 0, 0x3F, 0]));
        bytes.AddRange(JpegScanData);
        bytes.AddRange([0xFF, 0xD9]);
        return [.. bytes];
    }

    /// <summary>A JPEG segment: marker, big-endian length, then the parts as given.</summary>
    public static byte[] Segment(byte marker, params byte[][] parts)
    {
        var payload = parts.SelectMany(part => part).ToArray();
        var bytes = new byte[4 + payload.Length];
        bytes[0] = 0xFF;
        bytes[1] = marker;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2), (ushort)(payload.Length + 2));
        payload.CopyTo(bytes, 4);
        return bytes;
    }

    public static byte[] ExifSegment(byte[] tiff) => Segment(0xE1, "Exif\0\0"u8.ToArray(), tiff);

    /// <summary>A PNG: the signature, IHDR, the extra chunks given, IDAT, IEND.</summary>
    public static byte[] Png(params byte[][] extraChunks)
    {
        var bytes = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        bytes.AddRange(Chunk("IHDR", [0, 0, 0, 1, 0, 0, 0, 1, 8, 2, 0, 0, 0]));
        foreach (var chunk in extraChunks) bytes.AddRange(chunk);
        bytes.AddRange(Chunk("IDAT", [0x78, 0x9C, 1, 2, 3]));
        bytes.AddRange(Chunk("IEND", []));
        return [.. bytes];
    }

    /// <summary>A PNG chunk: big-endian length, type, data and a CRC (zeros: nothing here checks it).</summary>
    public static byte[] Chunk(string type, byte[] data)
    {
        var bytes = new byte[12 + data.Length];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)data.Length);
        Encoding.ASCII.GetBytes(type).CopyTo(bytes, 4);
        data.CopyTo(bytes, 8);
        return bytes;
    }

    /// <summary>
    /// A TIFF block holding IFD0 with a GPS pointer and a GPS IFD with latitude and longitude, as phones write it.
    /// Negative degrees are written with an S or W ref.
    /// </summary>
    public static byte[] GpsTiff(double latitudeDegrees, double longitudeDegrees, bool isLittleEndian = true)
    {
        var tiff = new byte[8 + 18 + 54 + 48];
        var writer = new TiffWriter(tiff, isLittleEndian);
        (isLittleEndian ? "II*\0"u8 : "MM\0*"u8).CopyTo(tiff);
        writer.UInt32(4, 8);
        writer.UInt16(8, 1); // IFD0: one entry, the GPS pointer
        writer.Entry(10, 0x8825, 4, 1, 26);
        writer.UInt16(26, 4); // GPS IFD: four entries
        writer.Entry(28, 1, 2, 2, latitudeDegrees < 0 ? 'S' : 'N');
        writer.Entry(40, 2, 5, 3, 80);
        writer.Entry(52, 3, 2, 2, longitudeDegrees < 0 ? 'W' : 'E');
        writer.Entry(64, 4, 5, 3, 104);
        writer.Rationals(80, Math.Abs(latitudeDegrees));
        writer.Rationals(104, Math.Abs(longitudeDegrees));
        return tiff;
    }

    /// <summary>
    /// A TIFF block whose IFD0 holds one entry, Orientation (0x0112), as a phone writes a portrait photo's turn: a
    /// SHORT with count 1 whose value sits at the start of the entry's value field. Type and count can be bent.
    /// </summary>
    public static byte[] OrientationTiff(ushort orientation, bool isLittleEndian = true, ushort type = 3,
        uint count = 1)
    {
        var tiff = new byte[8 + 2 + 12 + 4];
        var writer = new TiffWriter(tiff, isLittleEndian);
        (isLittleEndian ? "II*\0"u8 : "MM\0*"u8).CopyTo(tiff);
        writer.UInt32(4, 8);
        writer.UInt16(8, 1);
        writer.Entry(10, 0x0112, type, count, 0);
        writer.UInt16(18, orientation);
        return tiff;
    }

    private readonly ref struct TiffWriter(Span<byte> tiff, bool isLittleEndian)
    {
        private readonly Span<byte> _tiff = tiff;

        public void UInt16(int offset, ushort value)
        {
            if (isLittleEndian) BinaryPrimitives.WriteUInt16LittleEndian(_tiff[offset..], value);
            else BinaryPrimitives.WriteUInt16BigEndian(_tiff[offset..], value);
        }

        public void UInt32(int offset, uint value)
        {
            if (isLittleEndian) BinaryPrimitives.WriteUInt32LittleEndian(_tiff[offset..], value);
            else BinaryPrimitives.WriteUInt32BigEndian(_tiff[offset..], value);
        }

        /// <summary>A 12-byte IFD entry; an ASCII ref's letter sits in the value field itself.</summary>
        public void Entry(int offset, ushort tag, ushort type, uint count, uint valueOrOffset)
        {
            UInt16(offset, tag);
            UInt16(offset + 2, type);
            UInt32(offset + 4, count);
            if (type == 2) _tiff[offset + 8] = (byte)valueOrOffset;
            else UInt32(offset + 8, valueOrOffset);
        }

        /// <summary>Degrees, minutes and seconds as three rationals, seconds to 1/1000.</summary>
        public void Rationals(int offset, double degrees)
        {
            var whole = Math.Floor(degrees);
            var minutes = Math.Floor((degrees - whole) * 60);
            var seconds = ((degrees - whole) * 60 - minutes) * 60;
            uint[] values = [(uint)whole, 1, (uint)minutes, 1, (uint)Math.Round(seconds * 1000), 1000];
            for (var index = 0; index < values.Length; index++) UInt32(offset + index * 4, values[index]);
        }
    }
}
