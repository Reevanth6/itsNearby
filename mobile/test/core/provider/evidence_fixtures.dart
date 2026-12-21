import 'dart:typed_data';

// Claim files built from bytes (ST-054 m3b): JPEGs with EXIF GPS in either byte order, XMP and a
// Photoshop block, and PNG chunks, for the strip's tests and the chain's.

/// Bengaluru's 12° 58′ 30.12″ N, 77° 35′ 40.44″ E as EXIF rationals: what must not survive.
const gpsLatitude = [12, 1, 58, 1, 3012, 100];
const gpsLongitude = [77, 1, 35, 1, 4044, 100];

const soiMarker = [0xFF, 0xD8];
const eoiMarker = [0xFF, 0xD9];

List<int> jpegSegment(int marker, List<int> payload) => [
  0xFF,
  marker,
  (payload.length + 2) >> 8,
  (payload.length + 2) & 0xFF,
  ...payload,
];

List<int> asciiBytes(String text) => text.codeUnits;

/// A little- or big-endian TIFF block: IFD0 with the orientation (6, a quarter turn) and, unless
/// [hasGps] is false, the GPS pointer; the GPS IFD with both refs inline and both points outside.
Uint8List tiffBlock({
  bool hasGps = true,
  Endian endian = Endian.little,
  int gpsType = 5,
  int? gpsOffset,
  int? latitudeOffset,
}) {
  final data = ByteData(200);
  final isLittle = endian == Endian.little;
  data
    ..setUint8(0, isLittle ? 0x49 : 0x4D)
    ..setUint8(1, isLittle ? 0x49 : 0x4D)
    ..setUint16(2, 42, endian)
    ..setUint32(4, 8, endian);
  // IFD0 at 8: count, two entries, next IFD.
  data.setUint16(8, hasGps ? 2 : 1, endian);
  ifdEntry(data, 10, 0x0112, 3, 1, 6, endian);
  if (hasGps) ifdEntry(data, 22, 0x8825, 4, 1, gpsOffset ?? 40, endian);
  // The GPS IFD at 40: four entries.
  data.setUint16(40, 4, endian);
  ifdEntry(data, 42, 0x0001, 2, 2, 0x4E, endian); // 'N'
  ifdEntry(data, 54, 0x0002, gpsType, 3, latitudeOffset ?? 100, endian);
  ifdEntry(data, 66, 0x0003, 2, 2, 0x45, endian); // 'E'
  ifdEntry(data, 78, 0x0004, 5, 3, 124, endian);
  for (final (index, value) in gpsLatitude.indexed) {
    data.setUint32(100 + index * 4, value, endian);
  }
  for (final (index, value) in gpsLongitude.indexed) {
    data.setUint32(124 + index * 4, value, endian);
  }
  return data.buffer.asUint8List();
}

void ifdEntry(ByteData data, int at, int tag, int type, int count, int value, Endian endian) {
  data
    ..setUint16(at, tag, endian)
    ..setUint16(at + 2, type, endian)
    ..setUint32(at + 4, count, endian);
  if (type == 2) {
    data.setUint8(at + 8, value);
  } else if (type == 3) {
    data.setUint16(at + 8, value, endian);
  } else {
    data.setUint32(at + 8, value, endian);
  }
}

List<int> exifSegment(Uint8List tiff) => jpegSegment(0xE1, [...asciiBytes('Exif'), 0, 0, ...tiff]);

final xmpSegment = jpegSegment(
  0xE1,
  asciiBytes('http://ns.adobe.com/xap/1.0/\u0000<x:xmpmeta GPS="12.9"/>'),
);
final photoshopSegment = jpegSegment(0xED, asciiBytes('Photoshop 3.0\u00008BIM'));
final jfifSegment = jpegSegment(0xE0, [...asciiBytes('JFIF'), 0, 1, 1, 0, 0, 1, 0, 1, 0, 0]);
final tablesSegment = jpegSegment(0xDB, List.filled(65, 1));

/// A scan header and its entropy data, with stuffing (FF00) and a restart (FFD3) inside.
final scanData = [
  ...jpegSegment(0xDA, [1, 1, 0, 0, 63, 0]),
  0x12,
  0xFF,
  0x00,
  0x34,
  0xFF,
  0xD3,
  0x56,
];

Uint8List jpegOf(List<List<int>> segments, {bool hasEnd = true}) => Uint8List.fromList([
  ...soiMarker,
  for (final segment in segments) ...segment,
  if (hasEnd) ...eoiMarker,
]);

Uint8List standardJpeg({Uint8List? tiff}) => jpegOf([
  jfifSegment,
  exifSegment(tiff ?? tiffBlock()),
  xmpSegment,
  photoshopSegment,
  tablesSegment,
  scanData,
]);

bool containsBytes(Uint8List haystack, List<int> needle) {
  for (var start = 0; start + needle.length <= haystack.length; start++) {
    var isHere = true;
    for (var index = 0; index < needle.length && isHere; index++) {
      isHere = haystack[start + index] == needle[index];
    }
    if (isHere) return true;
  }
  return false;
}

List<int> rationalBytes(List<int> values, Endian endian) {
  final data = ByteData(values.length * 4);
  for (final (index, value) in values.indexed) {
    data.setUint32(index * 4, value, endian);
  }
  return data.buffer.asUint8List();
}

List<int> pngChunk(String type, List<int> data) => [
  ...(ByteData(4)..setUint32(0, data.length)).buffer.asUint8List(),
  ...asciiBytes(type),
  ...data,
  0,
  0,
  0,
  0, // the CRC: the walk doesn't read it
];

const pngSignatureBytes = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
