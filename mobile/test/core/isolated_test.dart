import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/isolated.dart';

void main() {
  test('a provider’s text is closed in, whatever marks it holds (S-84, S-17)', () {
    expect(isolated('Shop\u202e'), '\u2068Shop\u202e\u2069');
  });
}
