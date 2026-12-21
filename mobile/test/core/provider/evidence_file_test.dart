import 'dart:typed_data';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/provider/evidence_file.dart';

import 'evidence_fixtures.dart';

// A claim's evidence file on the phone (ST-054 m3b; design §9.8 steps 1 and 2; DEC-060 item 5;
// security S-9): its kind from its bytes, and a DOCUMENT photo without where it was taken.

void main() {
  group("a file's kind comes from its bytes (S-35)", () {
    test('PDF, JPEG and PNG by their signatures', () {
      expect(fileKindOf(Uint8List.fromList(asciiBytes('%PDF-1.7\n'))), EvidenceFileKind.pdf);
      expect(fileKindOf(standardJpeg()), EvidenceFileKind.jpeg);
      expect(fileKindOf(Uint8List.fromList([...pngSignatureBytes, 0])), EvidenceFileKind.png);
    });

    test('anything else, or too short to tell, is none of them', () {
      expect(fileKindOf(Uint8List.fromList(asciiBytes('GIF89a'))), isNull);
      expect(fileKindOf(Uint8List.fromList([0xFF, 0xD8])), isNull);
      expect(fileKindOf(Uint8List(0)), isNull);
    });

    test('each kind says what API-60.1 is told', () {
      expect(
        [for (final kind in EvidenceFileKind.values) kind.mimeType],
        ['application/pdf', 'image/jpeg', 'image/png'],
      );
    });
  });

  group("a DOCUMENT photo's location is removed (DEC-060 item 5)", () {
    for (final endian in [Endian.little, Endian.big]) {
      final order = endian == Endian.little ? 'II' : 'MM';

      test('$order: the GPS values and entries are zeroed; the orientation stays', () {
        final photo = standardJpeg(tiff: tiffBlock(endian: endian));
        expect(containsBytes(photo, rationalBytes(gpsLatitude, endian)), isTrue, reason: 'fixture');

        final cleaned = withoutLocation(photo, EvidenceFileKind.jpeg)!;

        expect(containsBytes(cleaned, rationalBytes(gpsLatitude, endian)), isFalse);
        expect(containsBytes(cleaned, rationalBytes(gpsLongitude, endian)), isFalse);
        final tiff = _tiffOf(cleaned);
        final data = ByteData.sublistView(tiff);
        expect(data.getUint16(40, endian), 0, reason: 'the GPS IFD holds no entry');
        expect(tiff.sublist(42, 42 + 4 * 12), everyElement(0));
        expect(data.getUint16(10, endian), 0x0112, reason: 'the orientation entry');
        expect(data.getUint16(18, endian), 6, reason: 'its quarter turn');
      });
    }

    test('XMP and Photoshop blocks go; the picture and its order stay', () {
      final cleaned = withoutLocation(standardJpeg(), EvidenceFileKind.jpeg)!;

      expect(containsBytes(cleaned, asciiBytes('ns.adobe.com/xap')), isFalse);
      expect(containsBytes(cleaned, asciiBytes('Photoshop')), isFalse);
      expect(
        cleaned,
        Uint8List.fromList([
          ...soiMarker,
          ...jfifSegment,
          ..._exifOf(cleaned),
          ...tablesSegment,
          ...scanData,
          ...eoiMarker,
        ]),
      );
    });

    test('a photo without GPS, or without EXIF, keeps its picture', () {
      final withoutGps = jpegOf([exifSegment(tiffBlock(hasGps: false)), tablesSegment, scanData]);
      expect(withoutLocation(withoutGps, EvidenceFileKind.jpeg), withoutGps);

      final plain = jpegOf([jfifSegment, tablesSegment, scanData]);
      expect(withoutLocation(plain, EvidenceFileKind.jpeg), plain);
    });

    test('a PDF is sent as it is', () {
      final pdf = Uint8List.fromList(asciiBytes('%PDF-1.7\n%%EOF'));
      expect(withoutLocation(pdf, EvidenceFileKind.pdf), same(pdf));
    });

    final refusals = <String, Uint8List>{
      'two EXIF blocks': jpegOf([exifSegment(tiffBlock()), exifSegment(tiffBlock()), scanData]),
      'no end of image': jpegOf([jfifSegment, scanData], hasEnd: false),
      'a segment past the end': Uint8List.fromList([...soiMarker, 0xFF, 0xDB, 0x40, 0x00, 1, 2]),
      'a length under 2': Uint8List.fromList([...soiMarker, 0xFF, 0xDB, 0x00, 0x01, ...eoiMarker]),
      'a marker cut after FF': Uint8List.fromList([...soiMarker, 0xFF]),
      'a length cut short': Uint8List.fromList([...soiMarker, 0xFF, 0xDB, 0x00]),
      'a zero after FF': Uint8List.fromList([...soiMarker, 0xFF, 0x00, ...eoiMarker]),
      'bytes that are not a marker': Uint8List.fromList([...soiMarker, 0x12, ...eoiMarker]),
      'scan data to the end': Uint8List.fromList([...soiMarker, ...scanData]),
      'a TIFF of another byte order': jpegOf([
        exifSegment(Uint8List.fromList([0x49, 0x4D, 42, 0, 8, 0, 0, 0])),
        scanData,
      ]),
      'a TIFF without 42': jpegOf([
        exifSegment(Uint8List.fromList([0x49, 0x49, 41, 0, 8, 0, 0, 0])),
        scanData,
      ]),
      'a TIFF under 8 bytes': jpegOf([
        exifSegment(Uint8List.fromList([0x49, 0x49, 42])),
        scanData,
      ]),
      'IFD0 past the end': jpegOf([
        exifSegment(Uint8List.fromList([0x49, 0x49, 42, 0, 0xF0, 0, 0, 0])),
        scanData,
      ]),
      'a GPS IFD past the end': standardJpeg(tiff: tiffBlock(gpsOffset: 250)),
      'a GPS value past the end': standardJpeg(tiff: tiffBlock(latitudeOffset: 180)),
      'a type TIFF does not have': standardJpeg(tiff: tiffBlock(gpsType: 13)),
    };
    for (final MapEntry(key: name, value: file) in refusals.entries) {
      test('refused, as the scan would block it: $name', () {
        expect(withoutLocation(file, EvidenceFileKind.jpeg), isNull);
      });
    }
  });

  group("a PNG's metadata chunks go (DEC-060 item 5)", () {
    final header = pngChunk('IHDR', List.filled(13, 1));
    final pixels = pngChunk('IDAT', [1, 2, 3]);
    final end = pngChunk('IEND', []);

    test('eXIf and the text chunks are dropped; the picture stays', () {
      final png = Uint8List.fromList([
        ...pngSignatureBytes,
        ...header,
        ...pngChunk('eXIf', tiffBlock()),
        ...pngChunk('iTXt', asciiBytes('XML:com.adobe.xmp')),
        ...pngChunk('tEXt', asciiBytes('Raw profile type exif')),
        ...pngChunk('zTXt', asciiBytes('Comment')),
        ...pixels,
        ...end,
      ]);

      expect(
        withoutLocation(png, EvidenceFileKind.png),
        Uint8List.fromList([...pngSignatureBytes, ...header, ...pixels, ...end]),
      );
    });

    test('a chunk past the end, or no IEND, is refused', () {
      final cut = Uint8List.fromList([...pngSignatureBytes, ...header.sublist(0, 20)]);
      expect(withoutLocation(cut, EvidenceFileKind.png), isNull);
      final endless = Uint8List.fromList([...pngSignatureBytes, ...header, ...pixels]);
      expect(withoutLocation(endless, EvidenceFileKind.png), isNull);
    });
  });
}

/// The EXIF segment of a cleaned JPEG: the one right after SOI and JFIF in the fixtures.
List<int> _exifOf(Uint8List jpeg) {
  final start = 2 + jfifSegment.length;
  final length = (jpeg[start + 2] << 8) | jpeg[start + 3];
  return jpeg.sublist(start, start + 2 + length);
}

Uint8List _tiffOf(Uint8List jpeg) => Uint8List.fromList(_exifOf(jpeg).sublist(10));
