import 'dart:math';

const _idBytes = 16;
const _valuesPerByte = 256;

/// 16 random bytes as 32 hex digits: an installation's id (DB-01.1) or a saved place's (LOC-02).
/// Pass `Random.secure()` unless a test needs a fixed sequence.
String randomId(Random random) => [
  for (var index = 0; index < _idBytes; index++)
    random.nextInt(_valuesPerByte).toRadixString(16).padLeft(2, '0'),
].join();
