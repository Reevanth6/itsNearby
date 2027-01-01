import 'dart:io';

import 'package:flutter_test/flutter_test.dart';

// Security ST-054 S-10: Android backup and device transfer leave out the app's stores, all kept by
// flutter_secure_storage with its default options in these two files (FlutterSecureStorageConfig),
// but for when a crash was last told (ExitRecords.kt; ST-088 S-7).
const _storeFiles = ['FlutterSecureStorage.xml', 'FlutterSecureKeyStorage.xml', 'FaultMarks.xml'];
const _rules = 'android/app/src/main/res/xml';

void main() {
  test('both backup rule files exclude every store file, in every section', () {
    final extraction = File('$_rules/data_extraction_rules.xml').readAsStringSync();
    final fullBackup = File('$_rules/backup_rules.xml').readAsStringSync();
    for (final file in _storeFiles) {
      final exclude = '<exclude domain="sharedpref" path="$file" />';
      expect(exclude.allMatches(extraction), hasLength(2), reason: 'cloud backup and transfer');
      expect(fullBackup, contains(exclude));
    }
  });

  test('the manifest uses them', () {
    final manifest = File('android/app/src/main/AndroidManifest.xml').readAsStringSync();
    expect(manifest, contains('android:dataExtractionRules="@xml/data_extraction_rules"'));
    expect(manifest, contains('android:fullBackupContent="@xml/backup_rules"'));
  });

  test('the app is in no cloud backup at all (security scan 2026-12-26)', () {
    // Nothing here is worth restoring, and a store added later under another name would otherwise
    // be backed up unnoticed. A device-to-device transfer ignores this on Android 12+, so the rules
    // stay.
    final manifest = File('android/app/src/main/AndroidManifest.xml').readAsStringSync();
    expect('android:allowBackup="false"'.allMatches(manifest), hasLength(1));
    expect(manifest, isNot(contains('android:allowBackup="true"')));
  });

  test('every store uses the default options those rules name', () {
    final stores = Directory('lib')
        .listSync(recursive: true)
        .whereType<File>()
        .where((file) => file.path.endsWith('.dart'))
        .map((file) => file.readAsStringSync())
        .where((source) => source.contains('FlutterSecureStorage('));
    for (final source in stores) {
      expect(source, isNot(contains('AndroidOptions(')), reason: 'another file name or namespace');
      expect(
        RegExp(r'FlutterSecureStorage\((?!\))').hasMatch(source),
        isFalse,
        reason: 'options given',
      );
    }
    expect(stores, isNotEmpty);
  });
}
