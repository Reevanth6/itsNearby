import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/session.dart';

import '../support/identity_api.dart';
import '../support/test_app.dart';

// A claim file picked in one session never stays in the cache for the next (ST-054 m3b, design
// §9.8, security S-9 "local copies"): sign-out and another account's sign-in sweep it.

void main() {
  late DateTime now;
  late FakeIdentityApi api;
  late FakePickCache cache;
  late ProviderContainer container;

  setUp(() {
    now = DateTime.utc(2026, 12, 21, 6, 30);
    api = FakeIdentityApi(() => now);
    cache = FakePickCache();
    container = testContainer(api.adapter, pickCache: cache, clock: () => now);
    addTearDown(container.dispose);
  });

  SessionNotifier session() => container.read(sessionProvider.notifier);

  test('a sign-out sweeps the pickers\' copies', () async {
    await session().signInWithCode('challenge-1', '123456');
    expect(cache.sweeps, 0);

    await session().signOut();

    expect(cache.sweeps, 1);
  });

  test("another user's sign-in sweeps them; the same user's refresh doesn't", () async {
    await session().signInWithCode('challenge-1', '123456');
    now = now.add(const Duration(hours: 1));
    await session().refresh();
    expect(cache.sweeps, 0);

    api.userId = 'user-2';
    await session().signInWithCode('challenge-2', '123456');

    expect(cache.sweeps, 1);
  });
}
