import 'dart:convert';

import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

/// BUG-048: the app brings the font its icons are drawn from. Without it a phone draws a box for
/// each, while a widget test passes, because the test engine doesn't miss a glyph.
void main() {
  testWidgets('the app bundles the font of its icons', (tester) async {
    final fonts = jsonDecode(await rootBundle.loadString('FontManifest.json')) as List<Object?>;
    final families = [for (final font in fonts) (font! as Map<String, Object?>)['family']];

    expect(Icons.search.fontPackage, isNull);
    expect(families, contains(Icons.search.fontFamily));
  });
}
