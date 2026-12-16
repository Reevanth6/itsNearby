namespace ItsNearby.Modules.Media;

/// <summary>
/// The one EXIF tag a stripped JPEG keeps (ST-052 slice 4 follow-up, design §26): a phone records a portrait photo's
/// turn in IFD0's Orientation instead of turning the pixels, so without it staff would see the storefront on its
/// side. A turn says nothing about where, when or on what device the photo was taken (security review S-6, S-7).
/// </summary>
public static class ExifOrientation
{
    private const ushort OrientationTag = 0x0112;
    private const ushort Upright = 1, LastOrientation = 8; // EXIF 2.3: 1 to 8; 1 needs no tag

    /// <summary>The turn a JPEG records, 2 to 8, or null when it is upright, records none or can't be read.</summary>
    public static ushort? Read(ReadOnlySpan<byte> jpeg)
    {
        if (ExifTiff.OfJpeg(jpeg) is not { } range || !ExifTiff.TryOpen(jpeg[range], out var reader)) return null;
        var orientation = reader.Short(reader.FirstIfdOffset, OrientationTag);
        return orientation is > Upright and <= LastOrientation ? orientation : null;
    }

    /// <summary>
    /// An APP1 Exif segment holding only the turn: a big-endian TIFF whose IFD0 has one entry, Orientation (SHORT,
    /// count 1, the value in the entry), and no next IFD. 36 bytes; the length field counts all but the marker.
    /// </summary>
    public static byte[] Segment(ushort orientation) =>
    [
        0xFF, JpegSegments.App1, 0, 34,
        .. "Exif\0\0"u8, .. "MM\0*"u8, 0, 0, 0, 8,           // TIFF header; IFD0 at 8
        0, 1,                                                // one entry
        0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)orientation, 0, 0, // Orientation, SHORT, 1, the value
        0, 0, 0, 0                                           // no next IFD
    ];
}
