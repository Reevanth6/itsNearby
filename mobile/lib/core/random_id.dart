import 'dart:math';

const _idBytes = 16;
const _valuesPerByte = 256;

/// 16 random bytes as 32 hex digits: an installation's id (DB-01.1) or a saved place's (LOC-02).
/// Pass `Random.secure()` unless a test needs a fixed sequence.
String randomId(Random random) => [
  for (var index = 0; index < _idBytes; index++)
    random.nextInt(_valuesPerByte).toRadixString(16).padLeft(2, '0'),
].join();

/// A random version-4 UUID ("xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx"): the per-run id of the
/// contact-click events (API-21.6), which the API reads in that form.
String randomUuid(Random random) {
  final hex = randomId(random);
  // The version nibble is 4, and the variant's two top bits are 10 (RFC 9562).
  final variant = (int.parse(hex[16], radix: 16) & 0x3 | 0x8).toRadixString(16);
  return '${hex.substring(0, 8)}-${hex.substring(8, 12)}-4${hex.substring(13, 16)}-'
      '$variant${hex.substring(17, 20)}-${hex.substring(20)}';
}
