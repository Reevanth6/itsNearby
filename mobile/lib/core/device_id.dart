import 'dart:math';

import 'package:flutter/services.dart' show PlatformException;
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import 'random_id.dart';

/// A random id for this installation, kept in the phone's secure storage under a key of its own.
/// Each purpose has its own id, so two of them never tell the same phone (ST-071 design §3).
class SecureDeviceId {
  // The default options on purpose: Android's backup rules exclude this plugin's default files
  // (res/xml/*_rules.xml, security ST-054 S-10). A name or namespace here needs a line there too.
  SecureDeviceId(this._key, {this._storage = const FlutterSecureStorage(), Random? random})
    : _random = random ?? Random.secure();

  final String _key;
  final FlutterSecureStorage _storage;
  final Random _random;

  /// Shared by every caller, so two first reads at once can't create two ids.
  Future<String>? _id;

  Future<String> read() => _id ??= _readOrCreate();

  Future<String> _readOrCreate() async {
    try {
      final stored = await _storage.read(key: _key);
      if (stored != null) return stored;
      final created = randomId(_random);
      await _storage.write(key: _key, value: created);
      return created;
    } on PlatformException {
      // Storage refused: a new id for this run only, as the web does without localStorage. The
      // per-device limits then count this run apart; the per-phone and per-IP limits still hold.
      return randomId(_random);
    }
  }
}
