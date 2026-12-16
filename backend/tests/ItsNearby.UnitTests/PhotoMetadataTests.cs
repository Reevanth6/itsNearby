using System.Buffers.Binary;
using ItsNearby.Modules.Media;
using ItsNearby.Modules.Media.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using static ItsNearby.UnitTests.ImageBytes;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-052 slice 4 (design §19–§22; security review ST-052 Q3, S-6, S-7): the GPS point a photo records is read in
/// memory, and the stored file keeps only what decodes the picture.
/// </summary>
public sealed class PhotoMetadataTests
{
    private const double Tolerance = 0.0001;
    private const int GpsPointerValueOffset = 18; // IFD0's one entry starts at 10; its value at 10 + 8

    [Theory]
    [InlineData(12.9716, 77.5946, true)]
    [InlineData(-33.8688, -151.2093, false)]
    public void The_point_a_jpeg_records_is_read_with_its_refs(double latitude, double longitude, bool isLittleEndian)
    {
        var photo = Jpeg(ExifSegment(GpsTiff(latitude, longitude, isLittleEndian)));

        var point = ExifGps.Read("image/jpeg", photo);

        Assert.NotNull(point);
        Assert.Equal(latitude, point.Value.LatitudeDegrees, Tolerance);
        Assert.Equal(longitude, point.Value.LongitudeDegrees, Tolerance);
    }

    [Fact]
    public void The_point_a_png_records_in_its_exif_chunk_is_read()
    {
        var point = ExifGps.Read("image/png", Png(Chunk("eXIf", GpsTiff(12.9716, 77.5946))));

        Assert.Equal(12.9716, point!.Value.LatitudeDegrees, Tolerance);
    }

    public static TheoryData<string, byte[]> FilesWithoutAPoint => new()
    {
        { "image/jpeg", Jpeg() },
        { "image/png", Png() },
        { "application/pdf", "%PDF-1.7"u8.ToArray() },
        { "image/jpeg", Jpeg(Segment(0xE1, "http://ns.adobe.com/xap/1.0/\0"u8.ToArray())) },
        { "image/jpeg", Jpeg(ExifSegment("XX*\0\0\0\0\0"u8.ToArray())) },
        { "image/jpeg", Jpeg(ExifSegment("II*\0"u8.ToArray())) },
        { "image/jpeg", Jpeg(ExifSegment(WithoutGpsPointer())) },
        { "image/jpeg", Jpeg(ExifSegment(WithUInt32At(48, 0xFFFFFFF0))) }, // rational offset past the block
        { "image/jpeg", Jpeg(ExifSegment(WithUInt32At(84, 0))) },          // a zero denominator
        { "image/jpeg", Jpeg(ExifSegment(WithUInt32At(44, 2))) },     // latitude is not three rationals
        { "image/jpeg", Jpeg(ExifSegment(WithUInt16At(42, 3))) },      // latitude is not rationals
        { "image/jpeg", Jpeg(ExifSegment(WithUInt16At(28, 9999))) },  // latitude ref entry tag changed
        { "image/jpeg", Jpeg(ExifSegment(WithUInt32At(4, 9999))) },        // IFD0 offset past the block
        { "image/jpeg", Jpeg(ExifSegment(WithUInt32At(4, 2))) },           // IFD0 offset inside the header
        { "image/jpeg", Jpeg(ExifSegment(WithUInt32At(GpsPointerValueOffset, 9999))) }, // GPS IFD offset past the block
        { "image/jpeg", Jpeg(ExifSegment(GpsTiff(12.9716, 77.5946)[..60])) }, // truncated mid-IFD
        { "image/jpeg", Jpeg(ExifSegment(GpsTiff(95, 77))) },           // latitude out of range
        { "image/jpeg", Jpeg(ExifSegment(GpsTiff(12, 190))) },          // longitude out of range
        { "image/jpeg", [0xFF, 0xD8, 0xFF] },
        { "image/png", [0x89, 0x50, 0x4E, 0x47] }
    };

    [Theory]
    [MemberData(nameof(FilesWithoutAPoint))]
    public void A_file_without_a_readable_point_has_none(string mimeType, byte[] file) =>
        Assert.Null(ExifGps.Read(mimeType, file));

    [Fact]
    public void An_ifd_claiming_more_entries_than_its_block_holds_is_read_only_within_the_block()
    {
        var tiff = WithUInt16At(26, 60000);
        Assert.NotNull(ExifGps.Read("image/jpeg", Jpeg(ExifSegment(tiff))));

        tiff = WithUInt16At(26, 60000);
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(64), 9999); // no longitude among the real entries
        Assert.Null(ExifGps.Read("image/jpeg", Jpeg(ExifSegment(tiff))));
    }

    [Fact]
    public void Exif_after_the_scan_starts_is_not_read() =>
        Assert.Null(ExifGps.Read("image/jpeg", [.. Jpeg()[..^2], .. ExifSegment(GpsTiff(1, 1)), 0xFF, 0xD9]));

    [Fact]
    public void A_jpeg_keeps_what_decodes_it_and_loses_its_metadata()
    {
        var icc = Segment(0xE2, "ICC_PROFILE\0"u8.ToArray(), [1, 1, 9]);
        var adobe = Segment(0xEE, "Adobe"u8.ToArray(), [0, 100]);
        var photo = Jpeg(ExifSegment(GpsTiff(12.97, 77.59)), icc, adobe,
            Segment(0xE1, "http://ns.adobe.com/xap/1.0/\0<gps/>"u8.ToArray()),
            Segment(0xED, "Photoshop 3.0\0"u8.ToArray()), Segment(0xFE, "a comment"u8.ToArray()),
            Segment(0xE2, "MPF\0"u8.ToArray(), [1, 2]), Segment(0xE9, [7]), Segment(0xE0, "JFXX\0"u8.ToArray()),
            Segment(0xEE, "NotAdobe"u8.ToArray()));
        byte[] withTrailer = [.. photo, .. Jpeg(ExifSegment(GpsTiff(1, 2)))]; // an MPF second image after EOI

        var stripped = MetadataStripper.Strip("image/jpeg", withTrailer)!;

        Assert.Equal(Jpeg(icc, adobe), stripped);
        Assert.Null(ExifGps.Read("image/jpeg", stripped));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_turned_jpeg_keeps_its_turn_after_jfif_and_nothing_else_of_its_exif(bool isLittleEndian)
    {
        var icc = Segment(0xE2, "ICC_PROFILE\0"u8.ToArray(), [1, 1, 9]);
        var photo = Jpeg(ExifSegment(OrientationTiff(6, isLittleEndian)), ExifSegment(GpsTiff(12.97, 77.59)), icc);

        var stripped = MetadataStripper.Strip("image/jpeg", photo)!;

        Assert.Equal(Jpeg(ExifSegment(OrientationTiff(6, isLittleEndian: false)), icc), stripped);
        Assert.Equal((ushort)6, ExifOrientation.Read(stripped));
        Assert.Null(ExifGps.Read("image/jpeg", stripped));
    }

    [Fact]
    public void A_turned_jpeg_without_jfif_has_its_turn_first()
    {
        const int JfifEnd = 2 + 18; // SOI, then the JFIF segment Jpeg() writes
        byte[] photo = [0xFF, 0xD8, .. ExifSegment(OrientationTiff(8)), .. Jpeg()[JfifEnd..]];

        var stripped = MetadataStripper.Strip("image/jpeg", photo);

        Assert.Equal([0xFF, 0xD8, .. ExifSegment(OrientationTiff(8, isLittleEndian: false)), .. Jpeg()[JfifEnd..]],
            stripped);
    }

    public static TheoryData<byte[], ushort?> TurnsRead => new()
    {
        { Jpeg(ExifSegment(OrientationTiff(3))), 3 },
        { Jpeg(ExifSegment(OrientationTiff(8, isLittleEndian: false))), 8 },
        { Jpeg(ExifSegment(OrientationTiff(1))), null },          // upright: nothing to keep
        { Jpeg(ExifSegment(OrientationTiff(0))), null },          // below EXIF's range
        { Jpeg(ExifSegment(OrientationTiff(9))), null },          // above it
        { Jpeg(ExifSegment(OrientationTiff(6, type: 4))), null }, // a LONG, not a SHORT
        { Jpeg(ExifSegment(OrientationTiff(6, count: 2))), null },
        { Jpeg(ExifSegment(GpsTiff(12.97, 77.59))), null },       // EXIF without a turn
        { Jpeg(ExifSegment("XX*\0\0\0\0\0"u8.ToArray())), null }, // not a TIFF header
        { Jpeg(), null }
    };

    [Theory]
    [MemberData(nameof(TurnsRead))]
    public void A_turn_is_read_only_when_ifd0_holds_one_in_exifs_range(byte[] photo, ushort? turn) =>
        Assert.Equal(turn, ExifOrientation.Read(photo));

    [Fact]
    public void A_png_keeps_what_decodes_it_and_loses_its_metadata()
    {
        var kept = new[] { "PLTE", "tRNS", "gAMA", "cHRM", "sRGB", "iCCP", "sBIT", "pHYs", "bKGD" }
            .Select(type => Chunk(type, [1])).ToArray();
        var dropped = new[] { "eXIf", "tEXt", "iTXt", "zTXt", "tIME", "acTL" }.Select(type => Chunk(type, [2]));
        byte[] withTrailer = [.. Png([.. kept, .. dropped]), .. "after IEND"u8.ToArray()];

        Assert.Equal(Png(kept), MetadataStripper.Strip("image/png", withTrailer));
    }

    public static TheoryData<string, byte[]> FilesThatCantBeWalked => new()
    {
        { "image/jpeg", Jpeg()[..^2] },                         // no EOI
        { "image/jpeg", [0xFF, 0xD8, 0xFF, 0xDB, 0x00] },       // a length cut short
        { "image/jpeg", [0xFF, 0xD8, 0xFF, 0xDB, 0x00, 0x01] }, // a length below 2
        { "image/jpeg", [0xFF, 0xD8, 0xFF, 0xDB, 0x00, 0x09] }, // a length past the end
        { "image/jpeg", [0xFF, 0xD8, 0x00, 0x00] },             // no marker
        { "image/jpeg", [0xFF, 0xD8, 0xFF, 0xFF] },             // fill bytes to the end
        { "image/jpeg", [0xFF, 0xD8, 0xFF, 0x00] },             // a stuffed zero where a marker should be
        { "image/jpeg", [0x00, 0xD8, 0xFF, 0xD9] },             // no SOI
        { "image/png", Png()[..^12] },                          // no IEND
        { "image/png", [.. Png()[..33], 0, 0, 0, 50, 73, 68, 65, 84, 0, 0, 0, 0] }, // a chunk past the end
        { "image/png", "not a png"u8.ToArray() }
    };

    [Theory]
    [MemberData(nameof(FilesThatCantBeWalked))]
    public void An_image_that_cant_be_walked_to_its_end_is_not_stripped(string mimeType, byte[] file) =>
        Assert.Null(MetadataStripper.Strip(mimeType, file));

    [Fact]
    public void A_jpeg_with_fill_bytes_and_scan_data_to_the_end_of_the_file_is_walked()
    {
        byte[] filled = [0xFF, 0xD8, 0xFF, .. Jpeg()[2..]];
        Assert.Equal(Jpeg(), MetadataStripper.Strip("image/jpeg", filled));

        // A progressive JPEG: a second table and scan after the first scan's data.
        byte[] progressive =
            [.. Jpeg()[..^2], .. Segment(0xC4, [0, 1]), .. Segment(0xDA, [1, 1, 0, 0, 0x3F, 0]), 0x42, 0xFF, 0xD9];
        Assert.Equal(progressive, MetadataStripper.Strip("image/jpeg", progressive));

        byte[] unterminatedScan = [.. Jpeg()[..^2], 0x01];
        Assert.Null(MetadataStripper.Strip("image/jpeg", unterminatedScan));
    }

    [Fact]
    public void A_type_without_a_strip_of_its_own_is_not_passed_through() =>
        Assert.Null(MetadataStripper.Strip("image/webp", [1, 2, 3]));

    [Fact]
    public void A_pdf_is_kept_as_it_is()
    {
        var pdf = "%PDF-1.7"u8.ToArray();
        Assert.Same(pdf, MetadataStripper.Strip("application/pdf", pdf));
    }

    [Theory]
    [InlineData(12.97160, 77.59460, "WITHIN_100_M")]
    [InlineData(12.97500, 77.59460, "WITHIN_1_KM")]  // about 380 m north
    [InlineData(12.99000, 77.59460, "OVER_1_KM")]    // about 2 km north
    public void The_band_is_the_distance_to_the_nearest_storefront(double latitude, double longitude, string band)
    {
        StorefrontPoint[] storefronts = [new(13.5, 78.0), new(12.9716, 77.5946)];

        Assert.Equal(band, GeotagBands.Of(new GpsPoint(latitude, longitude), storefronts, new MediaOptions()));
    }

    [Fact]
    public void A_photo_without_a_point_or_a_business_without_a_storefront_has_its_own_band()
    {
        Assert.Equal(GeotagBandCodes.NoGps, GeotagBands.Of(null, [new(12.97, 77.59)], new MediaOptions()));
        Assert.Equal(GeotagBandCodes.NoStorefront, GeotagBands.Of(new GpsPoint(12.97, 77.59), [], new MediaOptions()));
    }

    [Fact]
    public void A_kilometre_of_latitude_is_about_a_kilometre() =>
        Assert.Equal(1000, GeotagBands.DistanceMetres(new GpsPoint(12.0, 77.0), new(12.0 + 1 / 111.195, 77.0)), 1);

    private static byte[] WithoutGpsPointer()
    {
        var tiff = GpsTiff(12.97, 77.59);
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(10), 0x0110); // IFD0's only entry is now Model
        return tiff;
    }

    private static byte[] WithUInt32At(int offset, uint value)
    {
        var tiff = GpsTiff(12.97, 77.59);
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(offset), value);
        return tiff;
    }

    private static byte[] WithUInt16At(int offset, ushort value)
    {
        var tiff = GpsTiff(12.97, 77.59);
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(offset), value);
        return tiff;
    }
}
