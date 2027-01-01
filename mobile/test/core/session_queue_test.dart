import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/provider/live_status_queue.dart';
import 'package:itsnearby/core/session.dart';

import '../features/provider/provider_fixtures.dart';
import '../support/identity_api.dart';
import '../support/test_app.dart';

// The queued live-status changes go with the session that queued them (ST-054 design §9.3,
// security S-3), even before anything reads the queue: no screen of provider mode is open here.

void main() {
  late DateTime now;
  late FakeIdentityApi api;
  late FakeLiveStatusQueueStorage queue;
  late FakeSessionStore store;
  late ProviderContainer container;

  setUp(() {
    now = DateTime.utc(2026, 12, 20, 6, 30);
    api = FakeIdentityApi(() => now);
    queue = FakeLiveStatusQueueStorage();
    store = FakeSessionStore();
    container = testContainer(
      api.adapter,
      store: store,
      liveStatusQueueStorage: queue,
      clock: () => now,
    );
    addTearDown(container.dispose);
  });

  SessionNotifier session() => container.read(sessionProvider.notifier);

  test("another user's sign-in deletes the last user's queue", () async {
    await session().signInWithCode('challenge-1', '123456');
    queue.kept = storedQueue([queuedChange()]);
    api.userId = 'user-2';

    await session().signInWithCode('challenge-2', '123456');

    expect(queue.kept, isNull);
  });

  test("the same user's refresh keeps it", () async {
    await session().signInWithCode('challenge-1', '123456');
    queue.kept = storedQueue([queuedChange()]);
    now = now.add(const Duration(hours: 1));

    await session().refresh();

    expect(queue.kept, isNotNull);
  });

  test('a sign-in the Keystore refuses gives the queue to nobody (S-3)', () async {
    await session().signInWithCode('challenge-1', '123456');
    api.userId = 'user-2';
    store.failure = Exception('keystore');

    await expectLater(session().signInWithCode('challenge-2', '123456'), throwsA(anything));
    await container.read(liveStatusQueueProvider).put('user-2', queuedChange());

    expect(queue.kept, isNull);
  });
}
