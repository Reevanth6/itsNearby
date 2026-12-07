import 'dart:math';

import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/session_store.dart';

/// The Keystore/Keychain plugin's channel, answered from a map, or refusing while [isFailing].
class _FakeSecureStorage {
  _FakeSecureStorage() {
    TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger.setMockMethodCallHandler(
      _channel,
      _handle,
    );
    addTearDown(
      () => TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger
          .setMockMethodCallHandler(_channel, null),
    );
  }

  static const _channel = MethodChannel('plugins.it_nomads.com/flutter_secure_storage');

  final values = <String, String>{};
  final calls = <String>[];
  var isFailing = false;
  var isWriteFailing = false;

  Future<Object?> _handle(MethodCall call) async {
    final arguments = call.arguments as Map<Object?, Object?>;
    final key = arguments['key'] as String?;
    calls.add('${call.method} $key');
    if (isFailing || (isWriteFailing && call.method == 'write')) {
      throw PlatformException(code: 'Exception encountered', message: 'Keystore unavailable');
    }
    return switch (call.method) {
      'read' => values[key],
      'write' => values[key!] = arguments['value']! as String,
      'delete' => values.remove(key),
      _ => null,
    };
  }
}

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  test('the refresh token is written, read back and deleted in secure storage (DEC-009)', () async {
    final storage = _FakeSecureStorage();
    final store = SecureSessionStore();

    await store.writeRefreshToken('refresh-1');
    expect(storage.values, {SecureSessionStore.refreshTokenKey: 'refresh-1'});
    expect(await store.readRefreshToken(), 'refresh-1');

    await store.deleteRefreshToken();
    expect(storage.values, isEmpty);
    expect(await store.readRefreshToken(), isNull);
  });

  test('an unreadable token counts as none, so the user can sign in again', () async {
    final storage = _FakeSecureStorage()..isFailing = true;

    expect(await SecureSessionStore().readRefreshToken(), isNull);
    expect(storage.calls, ['read ${SecureSessionStore.refreshTokenKey}']);
  });

  test('the device id is created once, stored, and the same for every caller (DB-01.1)', () async {
    final storage = _FakeSecureStorage();
    final store = SecureSessionStore(random: Random(7));

    final ids = await Future.wait([store.deviceId(), store.deviceId()]);

    expect(ids[0], matches(RegExp(r'^[0-9a-f]{32}$')));
    expect(ids[1], ids[0]);
    expect(storage.values[SecureSessionStore.deviceIdKey], ids[0]);
    expect(storage.calls.where((call) => call.startsWith('write')), hasLength(1));
  });

  test('a stored device id is used as it is', () async {
    final storage = _FakeSecureStorage();
    storage.values[SecureSessionStore.deviceIdKey] = 'stored-device';

    expect(await SecureSessionStore().deviceId(), 'stored-device');
  });

  test('when storage refuses the device id, one is made for this run only', () async {
    final storage = _FakeSecureStorage()..isWriteFailing = true;
    final store = SecureSessionStore(random: Random(7));

    final id = await store.deviceId();

    expect(id, matches(RegExp(r'^[0-9a-f]{32}$')));
    expect(await store.deviceId(), id);
    expect(storage.values, isEmpty);
  });

  test('the app uses the secure store', () {
    final container = ProviderContainer();
    addTearDown(container.dispose);

    expect(container.read(sessionStoreProvider), isA<SecureSessionStore>());
  });
}
