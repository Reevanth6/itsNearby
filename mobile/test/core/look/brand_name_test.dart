import 'dart:convert';
import 'dart:io';

import 'package:flutter_test/flutter_test.dart';

// DEC-081: the name is provisional, so a change of it is one edit in each language's strings, with
// the drawn logo and the two files a phone reads before the app runs.

Map<String, Object?> stringsOf(String language) =>
    jsonDecode(File('lib/l10n/app_$language.arb').readAsStringSync()) as Map<String, Object?>;

void main() {
  final name = stringsOf('en')['appName']! as String;

  test('the name is typed once in each language, and the old one is gone', () {
    for (final language in ['en', 'kn']) {
      final strings = stringsOf(language);
      expect(strings['appName'], name);
      for (final MapEntry(:key, :value) in strings.entries) {
        if (key == 'appName' || value is! String) continue;
        expect(value, isNot(contains(name)), reason: '$key: use {appName}');
        expect(value.toLowerCase(), isNot(contains('itsnearby')), reason: key);
      }
    }
  });

  test('no screen types the name', () {
    final typed = RegExp("'[^']*($name|itsNearby)[^']*'");
    for (final file in Directory('lib').listSync(recursive: true).whereType<File>()) {
      if (!file.path.endsWith('.dart') || file.path.contains('generated')) continue;
      final code = file.readAsLinesSync().where((line) => !line.trimLeft().startsWith('//'));
      expect(code.where(typed.hasMatch), isEmpty, reason: file.path);
    }
  });

  test('the phone’s own list of apps shows the same name', () {
    final manifest = File('android/app/src/main/AndroidManifest.xml').readAsStringSync();
    expect(RegExp('android:label="([^"]+)"').firstMatch(manifest)?[1], name);
    final plist = File('ios/Runner/Info.plist').readAsStringSync();
    expect(
      RegExp(r'<key>CFBundleDisplayName</key>\s*<string>([^<]+)</string>').firstMatch(plist)?[1],
      name,
    );
  });
}
