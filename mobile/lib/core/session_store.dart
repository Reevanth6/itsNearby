import 'dart:math';

import 'package:flutter/services.dart' show PlatformException;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import 'random_id.dart';

/// What keeps a session across app restarts (ID-02, DEC-009). Mobile clients get the refresh token
/// in the API's answer and keep it here; the access token stays in memory only.
abstract interface class SessionStore {
  Future<String?> readRefreshToken();

  Future<void> writeRefreshToken(String refreshToken);

  Future<void> deleteRefreshToken();

  /// A random id for this installation, for the per-device sign-in limits (DB-01.1).
  Future<String> deviceId();
}

/// The Android Keystore and the iOS Keychain, through flutter_secure_storage.
class SecureSessionStore implements SessionStore {
  // The default options on purpose: Android's backup rules exclude this plugin's default files
  // (res/xml/*_rules.xml, security ST-054 S-10). A name or namespace here needs a line there too.
  SecureSessionStore({this._storage = const FlutterSecureStorage(), Random? random})
    : _random = random ?? Random.secure();

  static const refreshTokenKey = 'itsnearby.refreshToken';
  static const deviceIdKey = 'itsnearby.deviceId';

  final FlutterSecureStorage _storage;
  final Random _random;

  /// Shared by every caller, so two first sign-ins at once can't create two ids.
  Future<String>? _deviceId;

  @override
  Future<String?> readRefreshToken() async {
    try {
      return await _storage.read(key: refreshTokenKey);
    } on PlatformException {
      // An unreadable token (the Keystore key was reset) is no token: the user signs in again.
      // Without this the app would stay on "checking the session" for good.
      return null;
    }
  }

  @override
  Future<void> writeRefreshToken(String refreshToken) =>
      _storage.write(key: refreshTokenKey, value: refreshToken);

  @override
  Future<void> deleteRefreshToken() => _storage.delete(key: refreshTokenKey);

  @override
  Future<String> deviceId() => _deviceId ??= _readOrCreateDeviceId();

  Future<String> _readOrCreateDeviceId() async {
    try {
      final stored = await _storage.read(key: deviceIdKey);
      if (stored != null) return stored;
      final created = randomId(_random);
      await _storage.write(key: deviceIdKey, value: created);
      return created;
    } on PlatformException {
      // Storage refused: a new id for this run only, as the web does without localStorage. The
      // per-device limits then count this run apart; the per-phone and per-IP limits still hold.
      return randomId(_random);
    }
  }
}

final sessionStoreProvider = Provider<SessionStore>((ref) => SecureSessionStore());
