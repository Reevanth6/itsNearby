import 'package:flutter/services.dart';

/// Inter as the app draws it. The test font's letters are all as wide as they are high, so without
/// it a test of what fits on a line says nothing of a phone.
Future<void> loadAppFonts() async {
  final inter = FontLoader('Inter');
  for (final weight in ['Regular', 'SemiBold', 'Bold', 'ExtraBold']) {
    inter.addFont(rootBundle.load('assets/fonts/Inter-$weight.ttf'));
  }
  await inter.load();
}
