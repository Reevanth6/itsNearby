import 'dart:typed_data';

/// What a claim's evidence file is, from its first bytes (ST-054 m3b; security S-9, ST-053 S-35):
/// the name and the picker's word are never trusted.
enum EvidenceFileKind {
  pdf('application/pdf'),
  jpeg('image/jpeg'),
  png('image/png');

  const EvidenceFileKind(this.mimeType);

  final String mimeType;
}

/// API-60.1's limit for evidence (design §6); checked on the phone first, so nothing is asked for.
const evidenceMaxBytes = 10 * 1024 * 1024;

const _pdfSignature = [0x25, 0x50, 0x44, 0x46, 0x2D]; // %PDF-
const _jpegSignature = [0xFF, 0xD8, 0xFF];
const _pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

/// The file's kind, or null when it is none of the three.
EvidenceFileKind? fileKindOf(Uint8List bytes) {
  if (_startsWith(bytes, _pdfSignature)) return EvidenceFileKind.pdf;
  if (_startsWith(bytes, _jpegSignature)) return EvidenceFileKind.jpeg;
  if (_startsWith(bytes, _pngSignature)) return EvidenceFileKind.png;
  return null;
}

bool _startsWith(Uint8List bytes, List<int> prefix) {
  if (bytes.length < prefix.length) return false;
  for (var index = 0; index < prefix.length; index++) {
    if (bytes[index] != prefix[index]) return false;
  }
  return true;
}

/// A DOCUMENT photo without where it was taken (DEC-060 item 5; design §9.8 step 2), or null when
/// the image can't be walked to its end, which the server's scan would block anyway. A PDF comes
/// back as it is. In place where it can be, so the picture and its orientation stay as taken:
/// - a JPEG's EXIF GPS block is zeroed, values outside the block first; every other APP1 (XMP)
///   and APP13 (Photoshop's, which can embed XMP) is dropped; two EXIF blocks are refused;
/// - a PNG's `eXIf` and its text chunks (`iTXt`, `tEXt`, `zTXt`, where XMP and raw EXIF are kept)
///   are dropped; none of them draws the image.
Uint8List? withoutLocation(Uint8List bytes, EvidenceFileKind kind) => switch (kind) {
  EvidenceFileKind.pdf => bytes,
  EvidenceFileKind.jpeg => _jpegWithoutLocation(bytes),
  EvidenceFileKind.png => _pngWithoutLocation(bytes),
};

const _markerPrefix = 0xFF;
const _endOfImage = 0xD9;
const _startOfScan = 0xDA;
const _app1 = 0xE1;
const _app13 = 0xED;
const _exifHeader = [0x45, 0x78, 0x69, 0x66, 0x00, 0x00]; // Exif\0\0

Uint8List? _jpegWithoutLocation(Uint8List file) {
  final segments = _jpegSegments(file);
  if (segments == null) return null;
  final output = BytesBuilder(copy: false)..add(file.sublist(0, 2)); // SOI
  var exifBlocks = 0;
  for (final segment in segments) {
    final whole = Uint8List.sublistView(file, segment.start, segment.end);
    if (segment.marker == _app13) continue;
    if (segment.marker != _app1) {
      output.add(whole);
      continue;
    }
    if (!_startsWith(Uint8List.sublistView(file, segment.payloadStart, segment.end), _exifHeader)) {
      continue; // XMP, standard or extended
    }
    if (++exifBlocks > 1) return null;
    final copy = Uint8List.fromList(whole);
    final tiffStart = segment.payloadStart - segment.start + _exifHeader.length;
    if (!_zeroGps(Uint8List.sublistView(copy, tiffStart))) return null;
    output.add(copy);
  }
  return output.takeBytes();
}

typedef _JpegSegment = ({int marker, int start, int payloadStart, int end});

/// The segments after SOI up to and including EOI (as the server's `JpegSegments.Walk`), or null
/// when the file doesn't end cleanly.
List<_JpegSegment>? _jpegSegments(Uint8List file) {
  final segments = <_JpegSegment>[];
  var position = 2;
  while (position < file.length && file[position] == _markerPrefix) {
    final start = position;
    while (position < file.length && file[position] == _markerPrefix) {
      position++;
    }
    if (position >= file.length || file[position] == 0) return null;
    final marker = file[position++];
    if (marker == _endOfImage) {
      segments.add((marker: marker, start: start, payloadStart: position, end: position));
      return segments;
    }
    if (position + 2 > file.length) return null;
    final length = (file[position] << 8) | file[position + 1];
    if (length < 2 || position + length > file.length) return null;
    final payloadStart = position + 2;
    position += length;
    if (marker == _startOfScan) position = _endOfEntropyData(file, position);
    segments.add((marker: marker, start: start, payloadStart: payloadStart, end: position));
  }
  return null;
}

/// Where scan data ends: the next 0xFF that isn't stuffing (FF00) or a restart (FFD0 to FFD7).
int _endOfEntropyData(Uint8List file, int position) {
  while (position + 1 < file.length) {
    final next = file[position + 1];
    final isMarker = next != 0 && (next < 0xD0 || next > 0xD7);
    if (file[position] == _markerPrefix && isMarker) return position;
    position++;
  }
  return file.length;
}

const _gpsPointerTag = 0x8825;
const _entryBytes = 12;
const _inlineValueBytes = 4;

/// TIFF field types and their sizes in bytes (TIFF 6.0 §2, EXIF 2.3 §4.6.2).
const _typeBytes = {1: 1, 2: 1, 3: 2, 4: 4, 5: 8, 6: 1, 7: 1, 8: 2, 9: 4, 10: 8, 11: 4, 12: 8};

/// Zeroes the GPS IFD of the TIFF block in [tiff]: each value stored outside the IFD, then the
/// entries, then their count. False when an offset or a type falls outside what TIFF allows.
bool _zeroGps(Uint8List tiff) {
  final reader = _TiffReader.of(tiff);
  if (reader == null) return false;
  // The header is 8 bytes (checked by `of`), so IFD0's offset is there to read.
  final firstIfd = reader.long(4)!;
  if (!reader.isIfdInside(firstIfd)) return false;
  final gpsIfd = _gpsIfdOffset(reader, firstIfd);
  if (gpsIfd == null) return true;
  if (!reader.isIfdInside(gpsIfd)) return false;
  final count = reader.short(gpsIfd)!;
  for (var index = 0; index < count; index++) {
    if (!_zeroOutsideValue(reader, gpsIfd + 2 + index * _entryBytes)) return false;
  }
  tiff.fillRange(gpsIfd, gpsIfd + 2 + count * _entryBytes, 0);
  return true;
}

/// Where the GPS pointer of [ifd] (inside the block, checked) leads, or null when it has none.
int? _gpsIfdOffset(_TiffReader reader, int ifd) {
  final count = reader.short(ifd)!;
  for (var index = 0; index < count; index++) {
    final entry = ifd + 2 + index * _entryBytes;
    if (reader.short(entry) == _gpsPointerTag) return reader.long(entry + 8)!;
  }
  return null;
}

/// Zeroes the value of the entry at [entry] (inside an IFD that is inside the block, checked) when
/// it is stored elsewhere; false for a type TIFF doesn't have or a value past the block's end.
bool _zeroOutsideValue(_TiffReader reader, int entry) {
  final size = _typeBytes[reader.short(entry + 2)];
  if (size == null) return false;
  final valueBytes = size * reader.long(entry + 4)!;
  if (valueBytes <= _inlineValueBytes) return true;
  final offset = reader.long(entry + 8)!;
  if (offset + valueBytes > reader.bytes.length) return false;
  reader.bytes.fillRange(offset, offset + valueBytes, 0);
  return true;
}

/// Reads a TIFF block's numbers in its byte order, never past its end.
class _TiffReader {
  _TiffReader._(this.bytes, this.endian);

  static _TiffReader? of(Uint8List bytes) {
    if (bytes.length < 8) return null;
    final endian = switch ((bytes[0], bytes[1])) {
      (0x49, 0x49) => Endian.little,
      (0x4D, 0x4D) => Endian.big,
      _ => null,
    };
    if (endian == null) return null;
    final reader = _TiffReader._(bytes, endian);
    return reader.short(2) == 42 ? reader : null;
  }

  final Uint8List bytes;
  final Endian endian;

  late final _data = ByteData.sublistView(bytes);

  int? short(int offset) =>
      offset >= 0 && offset + 2 <= bytes.length ? _data.getUint16(offset, endian) : null;

  int? long(int offset) =>
      offset >= 0 && offset + 4 <= bytes.length ? _data.getUint32(offset, endian) : null;

  /// Whether an IFD's count and all its entries lie inside the block.
  bool isIfdInside(int offset) {
    final count = short(offset);
    return count != null && offset + 2 + count * _entryBytes <= bytes.length;
  }
}

const _pngSignatureBytes = 8;
const _pngFrameBytes = 12;
const _droppedPngChunks = {'eXIf', 'iTXt', 'tEXt', 'zTXt'};

Uint8List? _pngWithoutLocation(Uint8List file) {
  final output = BytesBuilder(copy: false)..add(file.sublist(0, _pngSignatureBytes));
  var position = _pngSignatureBytes;
  final data = ByteData.sublistView(file);
  while (position + _pngFrameBytes <= file.length) {
    final length = data.getUint32(position);
    final end = position + _pngFrameBytes + length;
    if (end > file.length) return null;
    final type = String.fromCharCodes(file, position + 4, position + 8);
    if (!_droppedPngChunks.contains(type)) output.add(Uint8List.sublistView(file, position, end));
    if (type == 'IEND') return output.takeBytes();
    position = end;
  }
  return null;
}
