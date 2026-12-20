import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/session.dart';
import 'package:itsnearby/features/provider/today/today_providers.dart';

import '../../support/identity_api.dart';
import '../../support/test_app.dart';
import 'today_test_support.dart';

void main() {
  late FakeIdentityApi api;
  late ProviderContainer container;

  setUp(() async {
    api = FakeIdentityApi(DateTime.now);
    container = testContainer(api.adapter);
    addTearDown(container.dispose);
    await container.read(sessionProvider.notifier).verifyCode('challenge-1', '123456');
  });

  test('the chosen business and branch are forgotten when the account changes (S-3)', () async {
    container.read(todaySelectionProvider.notifier)
      ..chooseBusiness('business-2')
      ..chooseBranch('branch-2');
    expect(container.read(todaySelectionProvider), (
      businessId: 'business-2',
      branchId: 'branch-2',
    ));

    container.read(todaySelectionProvider.notifier).forgetBranch();
    expect(container.read(todaySelectionProvider), (businessId: 'business-2', branchId: null));

    api.userId = 'user-2';
    await container.read(sessionProvider.notifier).verifyCode('challenge-2', '123456');

    expect(container.read(todaySelectionProvider), (businessId: null, branchId: null));
  });

  test('a second tap while one change is on its way sends nothing', () async {
    final answer = Completer<Object?>();
    api.answers[liveStatusPath()] = (_) => answer.future;
    final subscription = container.listen(quickStatusProvider('branch-1'), (_, _) {});
    addTearDown(subscription.close);
    final notifier = container.read(quickStatusProvider('branch-1').notifier);

    final first = notifier.set('BUSY', 2);
    await notifier.set('AVAILABLE', 2);
    answer.complete({'status': 'BUSY', 'expiresAt': '2026-12-20T08:30:00Z'});
    await first;

    expect(api.requestsTo(liveStatusPath()), hasLength(1));
    expect(container.read(quickStatusProvider('branch-1')), isA<QuickStatusSaved>());
  });

  test("an answer that comes after another account signed in isn't shown to it (m1 S-2)", () async {
    final answer = Completer<Object?>();
    api.answers[liveStatusPath()] = (_) => answer.future;
    final subscription = container.listen(quickStatusProvider('branch-1'), (_, _) {});
    addTearDown(subscription.close);
    final sending = container.read(quickStatusProvider('branch-1').notifier).set('BUSY', 2);
    await pumpEventQueue();

    api.userId = 'user-2';
    await container.read(sessionProvider.notifier).verifyCode('challenge-2', '123456');
    expect(container.read(quickStatusProvider('branch-1')), isA<QuickStatusIdle>());
    answer.complete({'status': 'BUSY', 'expiresAt': '2026-12-20T08:30:00Z'});
    await sending;

    expect(container.read(quickStatusProvider('branch-1')), isA<QuickStatusIdle>());
  });

  group('an answer that comes after the control has gone changes nothing', () {
    Future<void> answerAfterDispose(FutureOr<Object?> Function() answer) async {
      final gate = Completer<void>();
      api.answers[liveStatusPath()] = (_) async {
        await gate.future;
        return answer();
      };
      final subscription = container.listen(quickStatusProvider('branch-1'), (_, _) {});
      final sending = container.read(quickStatusProvider('branch-1').notifier).set('BUSY', 2);
      subscription.close();
      await container.pump();
      gate.complete();
      await sending;
    }

    test('a saved one', () async {
      await answerAfterDispose(() => {'status': 'BUSY', 'expiresAt': '2026-12-20T08:30:00Z'});
      expect(api.requestsTo(branchesPath()), isEmpty, reason: 'no list re-read for a gone control');
    });

    test('a failed one', () async {
      await answerAfterDispose(() => const FakeResponse(404, {'code': 'not_found'}));
      expect(container.read(quickStatusProvider('branch-1')), isA<QuickStatusIdle>());
    });
  });
}
