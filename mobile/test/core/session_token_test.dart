import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_problem.dart';
import 'package:itsnearby/core/session.dart';

import '../support/identity_api.dart';
import '../support/test_app.dart';

/// Design ST-043 §2 (DEC-033): the access token's freshness on the phone's own clock, one retry
/// after a 401, and a stored session whose account lacks consents (ID-02.0, DEC-006).
void main() {
  late DateTime now;
  late FakeIdentityApi api;
  late FakeSessionStore store;
  late ProviderContainer container;
  const historyPath = '/v1/me/search-history';

  setUp(() {
    now = DateTime.utc(2026, 12, 15, 10);
    api = FakeIdentityApi(() => now);
    store = FakeSessionStore(refreshToken: 'refresh-0');
    container = testContainer(api.adapter, store: store, clock: () => now);
    addTearDown(container.dispose);
  });

  SessionNotifier session() => container.read(sessionProvider.notifier);
  Session state() => container.read(sessionProvider);
  List<RequestOptions> refreshes() => api.requestsTo('/v1/auth/token/refresh');

  group("the token's freshness on the phone's clock (design §2.2)", () {
    test('a phone clock 20 minutes fast uses the token for its lifetime', () async {
      api.serverNow = () => now.subtract(const Duration(minutes: 20));
      await session().restore();

      now = now.add(const Duration(minutes: 14));
      await session().accessToken();

      // Before: the token looked expired at once, so every call rotated it.
      expect(refreshes(), hasLength(1));
    });

    test('a phone clock 20 minutes slow refreshes when the lifetime is over', () async {
      api.serverNow = () => now.add(const Duration(minutes: 20));
      await session().restore();

      now = now.add(const Duration(minutes: 15));
      await session().accessToken();

      // Before: the token looked fresh for 35 minutes and the API refused it.
      expect(refreshes(), hasLength(2));
    });

    for (final (reason, date) in [
      ('no Date', null),
      ("a Date that doesn't parse", ['yesterday']),
      ('a lifetime over an hour', ['Mon, 14 Dec 2026 10:00:00 GMT']),
      ('a lifetime that is not positive', ['Tue, 15 Dec 2026 10:30:00 GMT']),
    ]) {
      test('$reason: the expiry is compared with the phone\'s clock, as before', () async {
        api.answers['/v1/auth/token/refresh'] = (_) =>
            FakeResponse(200, api.signedIn('refresh-1'), {'date': ?date});
        await session().restore();

        now = now.add(const Duration(minutes: 14));
        expect(session().currentAccessToken(), 'access-for-refresh-1');
        now = now.add(const Duration(minutes: 1));
        expect(session().currentAccessToken(), isNull);
      });
    }

    test('the token held now is never refreshed for it (security ST-043 S-5)', () async {
      expect(session().currentAccessToken(), isNull);

      await session().restore();

      expect(session().currentAccessToken(), 'access-for-refresh-1');
      expect(refreshes(), hasLength(1));
    });
  });

  group('a 401 from a signed-in call (design §2.2, architect §9)', () {
    test('is tried once more with a new token', () async {
      await session().restore();
      var calls = 0;
      api.answers[historyPath] = (_) =>
          ++calls == 1 ? problem(401, 'unauthenticated') : {'items': []};

      await session().readSignedIn(historyPath, (json) => json);

      final asked = api.requestsTo(historyPath);
      expect(
        [for (final request in asked) request.headers['Authorization']],
        ['Bearer access-for-refresh-1', 'Bearer access-for-refresh-2'],
      );
      expect(store.refreshToken, 'refresh-2');
    });

    test('two calls refused on one token rotate it once', () async {
      await session().restore();
      api.answers[historyPath] = (request) =>
          request.headers['Authorization'] == 'Bearer access-for-refresh-1'
          ? problem(401, 'unauthenticated')
          : {'items': []};

      await Future.wait([
        session().readSignedIn(historyPath, (json) => json),
        session().sendSignedIn('DELETE', historyPath),
      ]);

      expect(refreshes(), hasLength(2), reason: 'one at start, one for both refused calls');
    });

    test('a second 401 reaches the caller, and isn\'t tried again', () async {
      await session().restore();
      api.answers[historyPath] = (_) => problem(401, 'unauthenticated');

      await expectLater(
        session().sendSignedIn('DELETE', historyPath),
        throwsA(isA<ApiProblem>().having((problem) => problem.status, 'status', 401)),
      );
      expect(api.requestsTo(historyPath), hasLength(2));
    });

    test('a session revoked elsewhere ends when its refresh is refused', () async {
      await session().restore();
      api.answers[historyPath] = (_) => problem(401, 'unauthenticated');
      api.answers['/v1/auth/token/refresh'] = (_) => problem(401, 'unauthenticated');

      await expectLater(session().sendSignedIn('DELETE', historyPath), throwsA(isA<ApiProblem>()));

      expect(state(), isA<GuestSession>());
      expect(store.refreshToken, isNull);
      expect(api.requestsTo(historyPath), hasLength(1));
    });

    test('another failure is not tried again', () async {
      await session().restore();
      api.answers[historyPath] = (_) => problem(503, 'dependency_unavailable');

      await expectLater(session().sendSignedIn('DELETE', historyPath), throwsA(isA<ApiProblem>()));

      expect(api.requestsTo(historyPath), hasLength(1));
      expect(refreshes(), hasLength(1));
    });
  });

  group('a stored session missing consents (design §2.1, ID-02.0)', () {
    test('comes back as missing them', () async {
      api.missingConsents = ['PRIVACY'];

      await session().restore();

      expect(state(), isA<ConsentsMissingSession>());
      expect(state().account?.id, 'user-1');
    });

    test('with its consents comes back signed in', () async {
      await session().restore();

      expect(state(), isA<SignedInSession>());
    });

    test('stays as it was when the consents can\'t be read', () async {
      api.answers['/v1/me/consents'] = (_) => problem(503, 'dependency_unavailable');

      await session().restore();

      expect(state(), isA<SignedInSession>());
    });

    test('keeps missing them through a token refresh', () async {
      api.missingConsents = ['TERMS'];
      await session().restore();

      await session().refresh();

      expect(state(), isA<ConsentsMissingSession>());
    });

    test('is signed in once they are recorded', () async {
      api.missingConsents = ['TERMS'];
      await session().restore();
      api.answers['/v1/me/consents'] = (request) => request.method == 'GET'
          ? {
              'missing': ['TERMS'],
              'currentVersions': {'TERMS': '2026-11'},
            }
          : const FakeResponse(204);

      await session().recordRequiredConsents();

      expect(state(), isA<SignedInSession>());
    });

    test('a 403 consent_required marks a signed-in session as missing them', () async {
      await session().restore();
      api.answers[historyPath] = (_) => problem(403, 'consent_required');

      await expectLater(session().sendSignedIn('DELETE', historyPath), throwsA(isA<ApiProblem>()));

      expect(state(), isA<ConsentsMissingSession>());
    });

    test('another 403 changes nothing', () async {
      await session().restore();
      api.answers[historyPath] = (_) => problem(403, 'forbidden');

      await expectLater(session().sendSignedIn('DELETE', historyPath), throwsA(isA<ApiProblem>()));

      expect(state(), isA<SignedInSession>());
    });

    test('a consents answer that arrives after a sign-out changes nothing (S-3)', () async {
      api.missingConsents = ['TERMS'];
      final gate = Completer<void>();
      api.answers['/v1/me/consents'] = (_) async {
        await gate.future;
        return {
          'missing': ['TERMS'],
          'currentVersions': {'TERMS': '2026-11'},
        };
      };
      final restoring = session().restore();
      await pumpEventQueue();

      await session().signOut();
      gate.complete();
      await restoring;

      expect(state(), isA<GuestSession>());
    });

    test('a 403 that arrives after a sign-out changes nothing (S-3)', () async {
      await session().restore();
      final gate = Completer<void>();
      api.answers[historyPath] = (_) async {
        await gate.future;
        return problem(403, 'consent_required');
      };
      final call = session().sendSignedIn('DELETE', historyPath);
      await pumpEventQueue();

      await session().signOut();
      gate.complete();
      await expectLater(call, throwsA(isA<ApiProblem>()));

      expect(state(), isA<GuestSession>());
    });

    test('a 403 that arrives after another user signed in changes nothing (S-3)', () async {
      await session().restore();
      final gate = Completer<void>();
      api.answers[historyPath] = (_) async {
        await gate.future;
        return problem(403, 'consent_required');
      };
      final call = session().sendSignedIn('DELETE', historyPath);
      await pumpEventQueue();
      await session().signOut();
      api.userId = 'user-2';
      await session().signInWithCode('challenge-1', '123456');

      gate.complete();
      await expectLater(call, throwsA(isA<ApiProblem>()));

      expect(state(), isA<SignedInSession>());
      expect(state().account?.id, 'user-2');
    });

    test('another account signing in is not marked as missing them', () async {
      api.missingConsents = ['TERMS'];
      await session().restore();
      api.userId = 'user-2';

      await session().signInWithCode('challenge-1', '123456');

      expect(state(), isA<SignedInSession>());
      expect(state().account?.id, 'user-2');
    });
  });

  test('a session has an account only when signed in, with or without its consents', () {
    const user = SessionUser(
      id: 'user-1',
      phoneMasked: '+91XXXXXX0001',
      preferredLocale: 'en',
      hasProviderAccess: false,
    );

    expect(const UnknownSession().account, isNull);
    expect(const GuestSession().account, isNull);
    expect(const SignedInSession(user).account, same(user));
    expect(const ConsentsMissingSession(user).account, same(user));
  });
}
