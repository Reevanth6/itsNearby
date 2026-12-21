import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/provider/provider_api.dart';
import 'package:itsnearby/core/session.dart';
import 'package:itsnearby/features/provider/status/live_status_changes.dart';

import '../../support/test_app.dart';
import 'live_status_changes_support.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// The live-status notifier: taps, clears and the answers a queued change gets (ST-054 m2a).

void main() {
  setUpChanges();

  group('a tap', () {
    setUp(signIn);

    test('online is saved, with no If-Match (architect F3)', () async {
      api.answers[liveStatusPath()] = (_) => saved;

      await changes().tap(tapOf('BUSY'));

      final request = api.requestsTo(liveStatusPath()).single;
      expect(request.headers.containsKey('If-Match'), isFalse);
      expect(branch1().result, isA<ChangeSaved>().having((r) => r.wasQueued, 'wasQueued', false));
      expect(storage.kept, isNull);
    });

    test('while one is on its way sends nothing', () async {
      final answer = Completer<Object?>();
      api.answers[liveStatusPath()] = (_) => answer.future;

      final first = changes().tap(tapOf('BUSY'));
      await changes().tap(tapOf('AVAILABLE'));
      await changes().clear('branch-1');
      answer.complete(saved);
      await first;

      expect(api.requestsTo(liveStatusPath()), hasLength(1));
    });

    test(
      'offline is queued with its key and tag, and sent after the next answer (AC-m2.8)',
      () async {
        api.answers[liveStatusPath()] = offline;

        await changes().tap(tapOf('BUSY'));

        final firstKey = api.requestsTo(liveStatusPath()).single.headers['Idempotency-Key'];
        expect(
          branch1().result,
          isA<ChangeQueued>().having((r) => r.hasReplaced, 'replaced', false),
        );
        expect(branch1().waiting?.idempotencyKey, firstKey);
        expect(kept().single.body, {'status': 'BUSY', 'durationHours': 2});
        expect(kept().single.liveStatusTag, 'sTag');

        api.answers[liveStatusPath()] = (_) => saved;
        await container.read(providerApiProvider).myBusinesses();
        await pumpEventQueue();

        final sent = api.requestsTo(liveStatusPath()).last;
        expect(sent.headers['Idempotency-Key'], firstKey, reason: 'the same change');
        expect(sent.headers['If-Match'], '"sTag"');
        expect(sent.data, {'status': 'BUSY', 'durationHours': 2});
        expect(branch1().result, isA<ChangeSaved>().having((r) => r.wasQueued, 'wasQueued', true));
        expect(branch1().waiting, isNull);
        expect(storage.kept, isNull);
      },
    );

    test('"Until closing" offline is never queued: it needs the server\'s end (§9.3)', () async {
      api.answers[liveStatusPath()] = offline;

      await changes().tap(tapOf('BUSY', hours: null));

      expect(branch1().result, isA<ChangeFailed>().having((r) => r.wasUntilClosing, 'until', true));
      expect(storage.kept, isNull);
    });

    test('a newer tap removes the waiting one before it is sent (§9.3)', () async {
      api.answers[liveStatusPath()] = offline;
      await changes().tap(tapOf('BUSY'));
      String? keptWhenSent;
      api.answers[liveStatusPath()] = (request) {
        keptWhenSent = storage.kept;
        return offline(request);
      };

      await changes().tap(tapOf('AVAILABLE'));

      expect(keptWhenSent, isNull, reason: 'the older change is gone before the newer one goes');
      expect(branch1().result, isA<ChangeQueued>().having((r) => r.hasReplaced, 'replaced', true));
      expect(kept().single.status, 'AVAILABLE');
    });

    test('a 429 holds the buttons until its Retry-After', () async {
      api.answers[liveStatusPath()] = (_) => problem(429, 'rate_limited', retryAfterSeconds: 65);

      await changes().tap(tapOf('BUSY'));

      expect(
        branch1().result,
        isA<ChangeFailed>().having((r) => r.tryAgainAt, 'at', now.add(const Duration(seconds: 65))),
      );
    });
  });

  group('a queued change answered with', () {
    Future<void> sendQueuedAnswering(Object answer) async {
      storage.kept = storedQueue([queuedChange()]);
      api.answers[liveStatusPath()] = (_) => answer;
      await signIn();
    }

    void expectDropped<T extends DropNotice>() {
      expect(branch1().notice, isA<T>());
      expect(branch1().waiting, isNull);
      expect(storage.kept, isNull);
    }

    void expectKeptFor(Duration wait) {
      expect(kept().single.notBefore, now.add(wait));
      expect(branch1().waiting?.notBefore, now.add(wait));
      expect(branch1().notice, isNull);
    }

    test('412 is dropped: the status changed elsewhere', () async {
      await sendQueuedAnswering(problem(412, 'version_conflict'));
      expectDropped<DroppedChangedElsewhere>();
    });

    test('404 is dropped: no access', () async {
      await sendQueuedAnswering(problem(404, 'not_found'));
      expectDropped<DroppedNoAccess>();
    });

    test('403 is dropped: no access', () async {
      await sendQueuedAnswering(problem(403, 'forbidden'));
      expectDropped<DroppedNoAccess>();
    });

    test('409 for a key used with another body is dropped', () async {
      await sendQueuedAnswering(problem(409, 'idempotency_key_reused'));
      expectDropped<DroppedRefused>();
    });

    test('another 4xx is dropped with its problem', () async {
      await sendQueuedAnswering(problem(422, 'invalid_state_transition'));
      expectDropped<DroppedRefused>();
    });

    test('409 while the same key is in flight is kept, and tried again later', () async {
      await sendQueuedAnswering(problem(409, 'idempotency_in_progress'));
      expectKeptFor(const Duration(seconds: 30));
    });

    test('429 is kept until its Retry-After', () async {
      await sendQueuedAnswering(problem(429, 'rate_limited', retryAfterSeconds: 65));
      expectKeptFor(const Duration(seconds: 65));
      expect(branch1().result, isA<ChangeFailed>().having((r) => r.tryAgainAt, 'at', isNotNull));
    });

    test('a Retry-After is clamped to 1 to 300 s', () async {
      await sendQueuedAnswering(problem(429, 'rate_limited', retryAfterSeconds: 900));
      expectKeptFor(const Duration(seconds: 300));
    });

    test('a Retry-After of 0 waits 1 s', () async {
      await sendQueuedAnswering(problem(503, 'dependency_unavailable', retryAfterSeconds: 0));
      expectKeptFor(const Duration(seconds: 1));
    });

    test('429 without a Retry-After waits 30 s', () async {
      await sendQueuedAnswering(problem(429, 'rate_limited'));
      expectKeptFor(const Duration(seconds: 30));
    });

    test('a 5xx is kept and waits, so its answers start no loop of sends', () async {
      await sendQueuedAnswering(problem(500, 'internal'));
      expectKeptFor(const Duration(seconds: 30));
      expect(api.requestsTo(liveStatusPath()), hasLength(1));
    });

    test('a 401 the session got past is kept and waits', () async {
      await sendQueuedAnswering(problem(401, 'unauthenticated'));
      expectKeptFor(const Duration(seconds: 30));
      expect(container.read(sessionProvider), isA<SignedInSession>());
    });

    test('403 for missing consents is kept as it is, and the consents are asked for', () async {
      await sendQueuedAnswering(problem(403, 'consent_required'));
      expect(container.read(sessionProvider), isA<ConsentsMissingSession>());
      expect(kept().single.notBefore, isNull);
    });

    test('no connection is kept as it is, for the next answer', () async {
      storage.kept = storedQueue([queuedChange()]);
      api.answers[liveStatusPath()] = offline;
      await signIn();
      expect(kept().single.notBefore, isNull);
      expect(branch1().result, isA<ChangeIdle>());
    });

    test('a 200 it cannot read is not sent again: it was set', () async {
      await sendQueuedAnswering(const {'unexpected': true});
      expect(storage.kept, isNull);
      expect(branch1().notice, isNull);
      expect(branch1().waiting, isNull);
    });
  });

  test('a clear removes the waiting change first, then sends the DELETE', () async {
    api.answers[liveStatusPath()] = offline;
    await signIn();
    await changes().tap(tapOf('BUSY'));
    api.answers[liveStatusPath()] = (request) =>
        request.method == 'DELETE' ? const FakeResponse(204) : saved;

    await changes().clear('branch-1');

    expect(api.requestsTo(liveStatusPath()).last.method, 'DELETE');
    expect(branch1().result, isA<ChangeCleared>());
    expect(storage.kept, isNull);
  });

  test('a clear that fails says why', () async {
    await signIn();
    api.answers[liveStatusPath()] = (_) => problem(404, 'not_found');

    await changes().clear('branch-1');

    expect(branch1().result, isA<ChangeFailed>().having((r) => r.problem.status, 'status', 404));
  });

  test('a notice is shown until it is dismissed', () async {
    storage.kept = storedQueue([queuedChange()]);
    api.answers[liveStatusPath()] = (_) => problem(412, 'version_conflict');
    await signIn();
    expect(branch1().notice, isNotNull);

    changes().dismissNotice('branch-1');

    expect(branch1().notice, isNull);
  });
}
