import 'package:flutter_test/flutter_test.dart';

/// Taps one pixel inside the top and the bottom of the 48 dp that a finger needs (UX-DS-13), around
/// the middle of [target], and calls [expectTapped] after each.
Future<void> expectWholeTapHeight(
  WidgetTester tester,
  Finder target, {
  required void Function(int taps) expectTapped,
}) async {
  final middle = tester.getCenter(target);
  var taps = 0;
  for (final dy in [-23.0, 23.0]) {
    await tester.tapAt(middle + Offset(0, dy));
    await tester.pumpAndSettle();
    expectTapped(++taps);
  }
}
