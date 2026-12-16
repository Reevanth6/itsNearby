namespace ItsNearby.Modules.Media;

/// <summary>
/// Rewrites an evidence image without its metadata (security review ST-052 S-6, S-7; architect §20), keeping only
/// what decodes the picture, so staff judge the image that was taken. JPEG keeps SOI, APP0 JFIF, APP2 ICC_PROFILE,
/// APP14 Adobe, the frame, table and scan segments, and EOI; it drops EXIF and XMP (APP1), IPTC (APP13), comments,
/// vendor APPs, an MPF second image and anything after EOI. A photo's turn alone is written back, as an EXIF segment
/// of its own (<see cref="ExifOrientation"/>, design §26). PNG keeps the chunks that decode the image and drops
/// text, eXIf, tIME and everything after IEND. Null when the file can't be walked to its end: the scan blocks it.
/// </summary>
public static class MetadataStripper
{
    private static readonly HashSet<byte> KeptJpegMarkers =
    [
        0xC0, 0xC1, 0xC2, 0xC3, 0xC5, 0xC6, 0xC7, 0xC9, 0xCA, 0xCB, 0xCD, 0xCE, 0xCF, // start of frame
        0xC4, 0xCC, 0xDB, 0xDD, 0xDC, // Huffman, arithmetic, quantisation tables; restart interval; lines
        JpegSegments.StartOfScan, JpegSegments.EndOfImage
    ];

    /// <summary>The image types the strip walks and the scan measures: one list, so they can't drift.</summary>
    public static readonly IReadOnlySet<string> ImageTypes = new HashSet<string>(["image/jpeg", "image/png"]);

    private static readonly HashSet<string> KeptPngChunks =
        ["IHDR", "PLTE", "IDAT", "IEND", "tRNS", "gAMA", "cHRM", "sRGB", "iCCP", "sBIT", "pHYs", "bKGD"];

    /// <summary>
    /// The file without metadata, or null when it isn't a whole JPEG or PNG. A PDF comes back as it is; any other
    /// type is null, so a type added to uploads later is blocked until it has a strip of its own (S-6, S-7).
    /// </summary>
    public static byte[]? Strip(string mimeType, byte[] file) => mimeType switch
    {
        "image/jpeg" => StripJpeg(file),
        "image/png" => StripPng(file),
        "application/pdf" => file,
        _ => null
    };

    private static byte[]? StripJpeg(byte[] file)
    {
        var segments = JpegSegments.Walk(file, out var endsCleanly);
        if (!endsCleanly) return null;
        var orientation = ExifOrientation.Read(file);
        using var stripped = new MemoryStream(file.Length);
        stripped.Write(file, 0, 2); // SOI
        foreach (var segment in segments.Where(segment => IsKept(file, segment)))
        {
            if (orientation is { } turn && segment.Marker != JpegSegments.App0) // JFIF stays first (design §26)
            {
                stripped.Write(ExifOrientation.Segment(turn));
                orientation = null;
            }
            stripped.Write(file.AsSpan(segment.Whole));
        }
        return stripped.ToArray();
    }

    private static bool IsKept(ReadOnlySpan<byte> file, JpegSegment segment)
    {
        var payload = file[segment.Payload];
        return segment.Marker switch
        {
            JpegSegments.App0 => payload.StartsWith("JFIF\0"u8),
            JpegSegments.App2 => payload.StartsWith("ICC_PROFILE\0"u8),
            JpegSegments.App14 => payload.StartsWith("Adobe"u8),
            _ => KeptJpegMarkers.Contains(segment.Marker)
        };
    }

    private static byte[]? StripPng(byte[] file)
    {
        var chunks = PngChunks.Walk(file, out var endsCleanly);
        if (!endsCleanly) return null;
        using var stripped = new MemoryStream(file.Length);
        stripped.Write(PngChunks.Signature);
        foreach (var chunk in chunks.Where(chunk => KeptPngChunks.Contains(chunk.Type)))
            stripped.Write(file.AsSpan(chunk.Whole));
        return stripped.ToArray();
    }
}
