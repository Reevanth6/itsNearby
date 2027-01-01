import 'dart:async';
import 'dart:convert';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/provider/live_status_queue.dart';
import 'package:itsnearby/core/session.dart';
import 'package:itsnearby/features/provider/status/live_status_changes.dart';

import '../../support/identity_api.dart';
import '../../support/test_app.dart';
import 'today_test_support.dart';

// What the live-status notifier's tests share (ST-054 m2a): one container for user-1's session,
// with a queue store that can be held. Each test file runs in its own isolate.

const saved = {'status': 'BUSY', 'expiresAt': '2026-12-20T08:30:00Z'};

/// A store whose reads, writes and deletes wait while [hold] is set.
class HeldStorage extends FakeLiveStatusQueueStorage {
  Completer<void>? hold;

  @override
  Future<String?> read() async {
    await hold?.future;
    return super.read();
  }

  @override
  Future<void> write(String queue) async {
    await hold?.future;
    await super.write(queue);
  }

  @override
  Future<void> delete() async {
    await hold?.future;
    await super.delete();
  }
}

Object offline(RequestOptions request) =>
    throw DioException.connectionError(requestOptions: request, reason: 'offline');

late FakeIdentityApi api;
late HeldStorage storage;
late ProviderContainer container;
late DateTime now;

LiveStatusChangesNotifier changes() => container.read(liveStatusChangesProvider.notifier);

BranchChanges branch1() => changes().changesOf('branch-1');

StatusTap tapOf(String status, {int? hours = 2}) => (
  branchId: 'branch-1',
  status: status,
  hours: hours,
  liveStatusTag: 'sTag',
  askAfterMinutes: 15,
);

List<QueuedLiveStatus> kept() => switch (storage.kept) {
  null => const [],
  final kept => [
    for (final entry in (jsonDecode(kept) as Map<String, dynamic>)['entries'] as List<dynamic>)
      QueuedLiveStatus.fromJson(entry as Map<String, dynamic>),
  ],
};

/// Signs [userId] in: the notifier builds for the account, loads the queue and sends what is due.
Future<void> signIn({String userId = 'user-1'}) async {
  api.userId = userId;
  await container.read(sessionProvider.notifier).signInWithCode('challenge-1', '123456');
  await pumpEventQueue();
}

/// A fresh container for each test, with the notifier listened to as the app's root does.
void setUpChanges() {
  TestWidgetsFlutterBinding.ensureInitialized();
  setUp(() {
    now = todayNow;
    api = FakeIdentityApi(() => now);
    storage = HeldStorage();
    container = testContainer(api.adapter, liveStatusQueueStorage: storage, clock: () => now);
    addTearDown(container.dispose);
    final subscription = container.listen(liveStatusChangesProvider, (_, _) {});
    addTearDown(subscription.close);
  });
}
