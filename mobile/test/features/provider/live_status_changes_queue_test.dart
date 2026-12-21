import 'dart:async';
import 'dart:io' show HttpDate;

import 'package:flutter/widgets.dart' show AppLifecycleState, WidgetsBinding;
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_problem.dart';
import 'package:itsnearby/core/provider/provider_api.dart';
import 'package:itsnearby/core/session.dart';
import 'package:itsnearby/features/provider/status/live_status_changes.dart';

import '../../support/test_app.dart';
import 'live_status_changes_support.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// The live-status notifier: when a queued change goes, and what a gone account leaves (ST-054
// m2a, design §9.3, security S-2, S-3).

void main() {
  setUpChanges();

  group('before sending, a queued change', () {
    test(
      'whose duration ran out on the phone\'s clock is dropped, unsent (DEC-060 item 4)',
      () async {
        storage.kept = storedQueue([
          queuedChange(queuedAt: todayNow.subtract(const Duration(hours: 2))),
        ]);
        await signIn();

        expect(branch1().notice, isA<DroppedExpired>());
        expect(api.requestsTo(liveStatusPath()), isEmpty);
        expect(storage.kept, isNull);
      },
    );

    test('whose duration ran out on the server\'s clock is dropped too', () async {
      api.serverNow = () => todayNow.add(const Duration(hours: 3));
      storage.kept = storedQueue([queuedChange(askAfterMinutes: 600)]);
      await signIn();

      expect(branch1().notice, isA<DroppedExpired>());
      expect(api.requestsTo(liveStatusPath()), isEmpty);
    });

    test('older than the configured minutes waits to be asked; "Send now" sends it', () async {
      storage.kept = storedQueue([
        queuedChange(queuedAt: todayNow.subtract(const Duration(minutes: 16))),
      ]);
      api.answers[liveStatusPath()] = (_) => saved;
      await signIn();

      expect(api.requestsTo(liveStatusPath()), isEmpty);
      expect(changes().needsAsking(branch1().waiting!), isTrue);

      await changes().sendNow('branch-1');
      expect(api.requestsTo(liveStatusPath()), hasLength(1));
      expect(storage.kept, isNull);
    });

    test('older by the server\'s clock waits to be asked too', () async {
      api.serverNow = () => todayNow.add(const Duration(minutes: 20));
      storage.kept = storedQueue([queuedChange()]);
      await signIn();

      expect(api.requestsTo(liveStatusPath()), isEmpty);
    });

    test('"Send now" for one whose duration ran out drops it', () async {
      storage.kept = storedQueue([
        queuedChange(queuedAt: todayNow.subtract(const Duration(minutes: 16))),
      ]);
      await signIn();
      now = todayNow.add(const Duration(hours: 2));

      await changes().sendNow('branch-1');

      expect(branch1().notice, isA<DroppedExpired>());
      expect(api.requestsTo(liveStatusPath()), isEmpty);
    });

    test('"Cancel" drops it and sends nothing', () async {
      storage.kept = storedQueue([
        queuedChange(queuedAt: todayNow.subtract(const Duration(minutes: 16))),
      ]);
      await signIn();

      await changes().cancelWaiting('branch-1');

      expect(branch1().waiting, isNull);
      expect(branch1().notice, isNull);
      expect(storage.kept, isNull);
      expect(api.requestsTo(liveStatusPath()), isEmpty);
    });

    test('waiting for its Retry-After is sent once it ends', () async {
      storage.kept = storedQueue([queuedChange()]);
      var answers = 0;
      api.answers[liveStatusPath()] = (_) =>
          ++answers == 1 ? problem(429, 'rate_limited', retryAfterSeconds: 1) : saved;
      await signIn();
      expect(kept(), hasLength(1));
      await container.read(providerApiProvider).myBusinesses();
      await pumpEventQueue();
      expect(api.requestsTo(liveStatusPath()), hasLength(1), reason: 'not before its wait ends');

      now = now.add(const Duration(seconds: 1));
      await Future<void>.delayed(const Duration(milliseconds: 1100));
      await pumpEventQueue();

      expect(api.requestsTo(liveStatusPath()), hasLength(2));
      expect(storage.kept, isNull);
    });

    test('whose wait ends after the clock was set back is asked about first (S-16)', () async {
      storage.kept = storedQueue([queuedChange(queuedAt: todayNow)]);
      api.answers[liveStatusPath()] = (_) => problem(429, 'rate_limited', retryAfterSeconds: 1);
      await signIn();
      api.answers[liveStatusPath()] = (_) => saved;
      // The phone's clock is set back while it waits: 90 minutes have passed by the API's.
      final serverTime = todayNow.add(const Duration(minutes: 90));
      api.answers[optionsPath] = (_) => FakeResponse(200, optionsJson, {
        'date': [HttpDate.format(serverTime)],
      });

      now = now.add(const Duration(seconds: 1));
      await Future<void>.delayed(const Duration(milliseconds: 1100));
      await pumpEventQueue();

      expect(api.requestsTo(liveStatusPath()), hasLength(1), reason: 'only the first send');
    });
  });

  group('the triggers', () {
    test('two at once send it once: one send a branch (§9.3)', () async {
      storage.kept = storedQueue([queuedChange()]);
      final answer = Completer<Object?>();
      api.answers[liveStatusPath()] = (_) => answer.future;
      await signIn();

      await container.read(providerApiProvider).myBusinesses();
      await container.read(providerApiProvider).myBusinesses();
      await changes().sendNow('branch-1');
      answer.complete(saved);
      await pumpEventQueue();

      expect(api.requestsTo(liveStatusPath()), hasLength(1));
    });

    test(
      'two passes at once send each branch once: each reads the branch as it gets to it',
      () async {
        storage.kept = storedQueue([
          queuedChange(),
          queuedChange(branchId: 'branch-2', idempotencyKey: 'key-2'),
        ]);
        final first = Completer<Object?>();
        api.answers[liveStatusPath()] = (_) => first.future;
        api.answers[liveStatusPath('branch-2')] = (_) => saved;
        await signIn();

        // A second pass while the first waits on branch-1: it sends branch-2.
        await container.read(providerApiProvider).myBusinesses();
        await pumpEventQueue();
        first.complete(saved);
        await pumpEventQueue();

        expect(api.requestsTo(liveStatusPath('branch-2')), hasLength(1));
        expect(api.requestsTo(liveStatusPath()), hasLength(1));
      },
    );

    test('resuming the app sends what is due', () async {
      api.answers[liveStatusPath()] = offline;
      await signIn();
      await changes().tap(tapOf('BUSY'));
      api.answers[liveStatusPath()] = (_) => saved;

      WidgetsBinding.instance
        ..handleAppLifecycleStateChanged(AppLifecycleState.inactive)
        ..handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      await pumpEventQueue();

      expect(api.requestsTo(liveStatusPath()), hasLength(2));
      expect(storage.kept, isNull);
    });

    test('a phone clock set back since the last answer still asks first (S-16)', () async {
      api.answers[liveStatusPath()] = offline;
      await signIn();
      await changes().tap(tapOf('BUSY'));
      api.answers[liveStatusPath()] = (_) => saved;
      // 90 minutes pass, and the phone's clock is set back to the tap: only the API's Date knows.
      final serverTime = todayNow.add(const Duration(minutes: 90));
      api.answers[optionsPath] = (_) => FakeResponse(200, optionsJson, {
        'date': [HttpDate.format(serverTime)],
      });

      WidgetsBinding.instance
        ..handleAppLifecycleStateChanged(AppLifecycleState.inactive)
        ..handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      await pumpEventQueue();

      expect(api.requestsTo(liveStatusPath()), hasLength(1), reason: 'only the offline tap');
      expect(changes().needsAsking(branch1().waiting!), isTrue);
    });

    test('a guest has nothing to send', () async {
      storage.kept = storedQueue([queuedChange()]);
      await changes().tap(tapOf('BUSY'));
      await changes().sendNow('branch-1');
      await changes().cancelWaiting('branch-1');
      await changes().clear('branch-1');

      expect(api.requestsTo(liveStatusPath()), isEmpty);
    });
  });

  group('the account changes while a send is on its way (S-2, S-3)', () {
    late Completer<Object?> answer;

    setUp(() async {
      answer = Completer<Object?>();
      storage.kept = storedQueue([queuedChange()]);
      api.answers[liveStatusPath()] = (_) => answer.future;
      await signIn();
      expect(branch1().isSending, isTrue);
    });

    test('a sign-out: the queue is deleted, and the late answer shows nothing', () async {
      await container.read(sessionProvider.notifier).signOut();
      answer.complete(saved);
      await pumpEventQueue();

      expect(storage.kept, isNull);
      expect(container.read(liveStatusChangesProvider), isEmpty);
    });

    test('another account: nothing of the last one is kept or shown', () async {
      await signIn(userId: 'user-2');
      answer.complete(problem(429, 'rate_limited', retryAfterSeconds: 60));
      await pumpEventQueue();

      expect(storage.kept, isNull);
      expect(container.read(liveStatusChangesProvider), isEmpty);
    });

    test('the same account signing in again gets nothing of the earlier session', () async {
      await container.read(sessionProvider.notifier).signOut();
      await signIn();
      answer.complete(saved);
      await pumpEventQueue();

      expect(container.read(liveStatusChangesProvider), isEmpty);
    });
  });

  group('an online tap answered after another account signed in shows nothing (m1 S-2)', () {
    for (final (name, answerOf) in [
      ('saved', () => saved),
      ('refused', () => problem(429, 'rate_limited', retryAfterSeconds: 60)),
    ]) {
      test(name, () async {
        await signIn();
        final answer = Completer<Object?>();
        api.answers[liveStatusPath()] = (_) => answer.future;
        final tap = changes().tap(tapOf('BUSY'));
        await pumpEventQueue();

        await signIn(userId: 'user-2');
        answer.complete(answerOf());
        await tap;
        await pumpEventQueue();

        expect(container.read(liveStatusChangesProvider), isEmpty);
        expect(storage.kept, isNull);
      });
    }
  });

  group('the account goes while the queue is read or written (S-2)', () {
    /// Another call learns the consents were withdrawn: the account is gone at once, before the
    /// notifier builds again.
    Future<void> consentsWithdrawn() async {
      api.answers[schedulePath()] = (_) => problem(403, 'consent_required');
      await expectLater(
        container.read(providerApiProvider).branchSchedule('branch-1'),
        throwsA(isA<ApiProblem>()),
      );
      expect(container.read(sessionProvider), isA<ConsentsMissingSession>());
    }

    Future<void> queueOffline() async {
      api.answers[liveStatusPath()] = offline;
      await signIn();
      await changes().tap(tapOf('BUSY'));
      expect(branch1().waiting, isNotNull);
    }

    test('a tap replacing a waiting change sends nothing after it', () async {
      await queueOffline();
      final sends = api.requestsTo(liveStatusPath()).length;
      storage.hold = Completer<void>();

      final tap = changes().tap(tapOf('CLOSED'));
      await consentsWithdrawn();
      storage.hold!.complete();
      await tap;

      expect(api.requestsTo(liveStatusPath()), hasLength(sends));
      expect(container.read(liveStatusChangesProvider), isEmpty);
    });

    test('a clear sends no DELETE after the waiting change is removed', () async {
      await queueOffline();
      storage.hold = Completer<void>();

      final clear = changes().clear('branch-1');
      await consentsWithdrawn();
      storage.hold!.complete();
      await clear;

      expect(api.requestsTo(liveStatusPath()).where((r) => r.method == 'DELETE'), isEmpty);
    });

    test('a waiting change is not sent by the answer that ended the account', () async {
      await queueOffline();
      final sends = api.requestsTo(liveStatusPath()).length;
      api.answers[liveStatusPath()] = (_) => saved;

      await consentsWithdrawn();
      await pumpEventQueue();

      expect(api.requestsTo(liveStatusPath()), hasLength(sends));
    });

    test('a tap that fails to connect during a sign-out is not written after it (S-3)', () async {
      await signIn();
      final answer = Completer<void>();
      api.answers[liveStatusPath()] = (request) async {
        await answer.future;
        return offline(request);
      };
      final tap = changes().tap(tapOf('BUSY'));
      await pumpEventQueue();
      storage.hold = Completer<void>();

      // The sign-out has asked for the queue's removal; the session ends once it is done.
      final signingOut = container.read(sessionProvider.notifier).signOut();
      await pumpEventQueue();
      answer.complete();
      await pumpEventQueue();
      storage.hold!.complete();
      await Future.wait([signingOut, tap]);

      expect(container.read(sessionProvider), isA<GuestSession>());
      expect(storage.kept, isNull);
    });
  });
}
