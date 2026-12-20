import 'dart:async';
import 'dart:convert';

import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/provider/live_status_queue.dart';

import '../../features/provider/provider_fixtures.dart';
import '../../support/test_app.dart';

/// A store whose next write is held until [release] is called.
class _HeldStorage extends FakeLiveStatusQueueStorage {
  final release = Completer<void>();

  @override
  Future<void> write(String queue) async {
    await release.future;
    await super.write(queue);
  }
}

const _channel = MethodChannel('plugins.it_nomads.com/flutter_secure_storage');

void main() {
  TestWidgetsFlutterBinding.ensureInitialized();

  late FakeLiveStatusQueueStorage storage;
  late LiveStatusQueue queue;

  setUp(() async {
    storage = FakeLiveStatusQueueStorage();
    queue = LiveStatusQueue(storage);
    // The session adopted user-1's account: from now on user-1 may change the queue.
    await queue.ownedBy('user-1');
  });

  test('keeps one change a branch: a newer one takes its place', () async {
    await queue.put('user-1', queuedChange(idempotencyKey: 'key-1'));
    await queue.put('user-1', queuedChange(branchId: 'branch-2', idempotencyKey: 'key-2'));
    await queue.put('user-1', queuedChange(idempotencyKey: 'key-3', status: 'AVAILABLE'));

    final entries = await queue.entriesOf('user-1');
    expect([for (final entry in entries) entry.idempotencyKey], ['key-2', 'key-3']);
    expect(entries.last.status, 'AVAILABLE');
  });

  test('writes the version, the user and the first body exactly (§9.3)', () async {
    await queue.put('user-1', queuedChange(notBefore: DateTime.utc(2026, 12, 20, 7)));

    final json = jsonDecode(storage.kept!) as Map<String, dynamic>;
    expect(json['v'], 1);
    expect(json['userId'], 'user-1');
    final entry = (json['entries'] as List<dynamic>).single as Map<String, dynamic>;
    expect(entry['body'], {'status': 'BUSY', 'durationHours': 2});
    expect(entry['notBefore'], '2026-12-20T07:00:00.000Z');
    final read = (await queue.entriesOf('user-1')).single;
    expect(read.notBefore, DateTime.utc(2026, 12, 20, 7));
    expect(read.queuedAt, DateTime.utc(2026, 12, 20, 6, 30));
  });

  test('removes an entry only while it is the one with that key (compare-and-delete)', () async {
    await queue.put('user-1', queuedChange(idempotencyKey: 'key-2'));

    expect(await queue.remove('user-1', 'branch-1', 'key-1'), isFalse);
    expect(await queue.entriesOf('user-1'), hasLength(1));
    expect(await queue.remove('user-1', 'branch-1', 'key-2'), isTrue);
    expect(storage.kept, isNull, reason: 'an empty queue leaves no key behind');
  });

  test('replaces an entry only while it is still there', () async {
    await queue.put('user-1', queuedChange(idempotencyKey: 'key-2'));
    final later = DateTime.utc(2026, 12, 20, 7);

    await queue.replace('user-1', queuedChange(idempotencyKey: 'key-1').waitingUntil(later));
    expect((await queue.entriesOf('user-1')).single.notBefore, isNull);

    await queue.replace('user-1', queuedChange(idempotencyKey: 'key-2').waitingUntil(later));
    expect((await queue.entriesOf('user-1')).single.notBefore, later);
  });

  test("another user's queue is deleted unread (S-3)", () async {
    storage.kept = storedQueue([queuedChange()], userId: 'user-2');

    expect(await queue.entriesOf('user-1'), isEmpty);
    expect(storage.kept, isNull);
  });

  test('a queue of another version is deleted unread', () async {
    storage.kept = jsonEncode({'v': 2, 'userId': 'user-1', 'entries': <Object>[]});

    expect(await queue.entriesOf('user-1'), isEmpty);
    expect(storage.kept, isNull);
  });

  for (final (name, kept) in [
    ('not JSON', 'not json'),
    ('another shape', '[1]'),
    ('an entry that does not read', storedQueue([]).replaceFirst('[]', '[{"branchId": 1}]')),
  ]) {
    test('a queue that does not read ($name) is deleted and reported without it (S-5)', () async {
      final reported = collectReportedErrors();
      storage.kept = kept;

      expect(await queue.entriesOf('user-1'), isEmpty);
      expect(storage.kept, isNull);
      expect(reported.single.exception.toString(), isNot(contains('branch')));
    });
  }

  test('a store that refuses is reported, and the next operation goes on', () async {
    final reported = collectReportedErrors();
    storage.failure = Exception('keystore');

    expect(await queue.entriesOf('user-1'), isEmpty);
    await queue.put('user-1', queuedChange());
    await queue.forget();
    expect(reported, hasLength(4), reason: 'the two reads, the write and the delete');

    storage.failure = null;
    await queue.ownedBy('user-1');
    await queue.put('user-1', queuedChange());
    expect(await queue.entriesOf('user-1'), hasLength(1));
  });

  test('a forget asked during a write runs after it, so nothing is left (CS-45)', () async {
    final held = _HeldStorage();
    final queue = LiveStatusQueue(held);
    await queue.ownedBy('user-1');

    final putting = queue.put('user-1', queuedChange());
    final forgetting = queue.forget();
    held.release.complete();
    await Future.wait([putting, forgetting]);

    expect(held.kept, isNull);
  });

  test('the secure store uses the key the backup rules cover', () {
    expect(SecureLiveStatusQueueStorage.key, 'itsnearby.provider.liveStatusQueue');
  });

  test('the app keeps it in secure storage, under that key, through one keeper', () async {
    final values = <String, String>{};
    final messenger = TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger;
    messenger.setMockMethodCallHandler(_channel, (call) async {
      final arguments = call.arguments as Map<Object?, Object?>;
      final key = arguments['key']! as String;
      return switch (call.method) {
        'write' => values[key] = arguments['value']! as String,
        'delete' => values.remove(key),
        _ => values[key],
      };
    });
    addTearDown(() => messenger.setMockMethodCallHandler(_channel, null));
    final container = ProviderContainer();
    addTearDown(container.dispose);
    final secure = container.read(liveStatusQueueStorageProvider);

    await secure.write('{"v":1}');
    expect(values, {SecureLiveStatusQueueStorage.key: '{"v":1}'});
    expect(await secure.read(), '{"v":1}');
    await secure.delete();
    expect(values, isEmpty);
    expect(container.read(liveStatusQueueProvider), same(container.read(liveStatusQueueProvider)));
  });

  group('changes nothing for an account the session has not adopted last', () {
    final change = queuedChange();

    Future<void> expectUnchanged(String userId) async {
      final before = storage.kept;
      await queue.put(userId, queuedChange(status: 'CLOSED', idempotencyKey: 'key-2'));
      await queue.replace(userId, change.waitingUntil(DateTime.utc(2026, 12, 20, 7)));
      expect(await queue.remove(userId, change.branchId, change.idempotencyKey), isFalse);
      expect(storage.kept, before);
    }

    test('another user', () async {
      storage.kept = storedQueue([change], userId: 'user-2');
      await queue.ownedBy('user-2');

      await expectUnchanged('user-1');
    });

    test(
      'anyone after a forget, until an adoption: a change failing during a sign-out (S-3)',
      () async {
        await queue.forget();

        await expectUnchanged('user-1');
        expect(storage.kept, isNull);
        expect(await queue.entriesOf('user-1'), isEmpty, reason: 'a read gives it back to nobody');
        await expectUnchanged('user-1');
      },
    );

    test('anyone, before the session adopts an account', () async {
      storage.kept = storedQueue([change]);
      queue = LiveStatusQueue(storage);

      await expectUnchanged('user-1');
    });
  });

  group('a queued change', () {
    test('has run out once its duration has passed since the tap', () {
      final change = queuedChange(durationHours: 2);
      final tapped = change.queuedAt;

      expect(change.hasRunOutAt(tapped.add(const Duration(minutes: 119))), isFalse);
      expect(change.hasRunOutAt(tapped.add(const Duration(hours: 2))), isTrue);
    });

    test('is asked about once older than its minutes', () {
      final change = queuedChange(askAfterMinutes: 15);
      final tapped = change.queuedAt;

      expect(change.needsAskingAt(tapped.add(const Duration(minutes: 15))), isFalse);
      expect(change.needsAskingAt(tapped.add(const Duration(minutes: 16))), isTrue);
    });
  });
}
