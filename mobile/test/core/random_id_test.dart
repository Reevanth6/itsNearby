import 'dart:math';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/random_id.dart';

void main() {
  test('is 16 random bytes as 32 lower-case hex digits, small bytes padded', () {
    final id = randomId(_Bytes([0, 15, 255]));

    expect(id, '000fff${'000fff' * 4}00');
    expect(randomId(Random.secure()), matches(RegExp(r'^[0-9a-f]{32}$')));
  });
}

/// Hands out [bytes] in turn, again and again.
class _Bytes implements Random {
  _Bytes(this.bytes);

  final List<int> bytes;
  var _next = 0;

  @override
  int nextInt(int max) {
    expect(max, 256);
    return bytes[_next++ % bytes.length];
  }

  @override
  bool nextBool() => throw UnimplementedError();

  @override
  double nextDouble() => throw UnimplementedError();
}
