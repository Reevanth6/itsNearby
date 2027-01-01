import 'dart:math';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_problem.dart';
import 'package:itsnearby/core/provider/provider_api.dart';
import 'package:itsnearby/core/provider/provider_models.dart';
import 'package:itsnearby/core/session.dart';

import '../../features/provider/provider_fixtures.dart';
import '../../support/identity_api.dart';
import '../../support/test_app.dart';

void main() {
  late FakeIdentityApi api;
  late ProviderContainer container;
  late ProviderApi provider;

  setUp(() async {
    api = FakeIdentityApi(DateTime.now);
    container = testContainer(api.adapter);
    addTearDown(container.dispose);
    await container.read(sessionProvider.notifier).signInWithCode('challenge-1', '123456');
    provider = ProviderApi(container.read(sessionProvider.notifier), random: Random(1));
  });

  test('myBusinesses reads API-40.1 and keeps only the roles it knows (S-4)', () async {
    api.answers['/v1/provider/businesses'] = (_) => {
      'items': [
        businessJson(
          nameKn: 'ರವಿ ಸ್ಟೋರ್ಸ್',
          roles: ['CATALOG_EDITOR', 'BRANCH_MANAGER', 'AUDITOR'],
        ),
        businessJson(id: 'business-2', roles: []),
      ],
    };

    final businesses = await provider.myBusinesses();

    expect(businesses.first.roles, {BusinessRole.branchManager, BusinessRole.catalogEditor});
    expect(businesses.first.mainRole, BusinessRole.branchManager, reason: 'the strongest one');
    expect(businesses.first.isOwner, isFalse);
    expect(businesses.first.nameIn('kn'), 'ರವಿ ಸ್ಟೋರ್ಸ್');
    expect(businesses.first.nameIn('en'), 'Ravi Stores');
    expect(businesses.last.mainRole, isNull, reason: "a draft's creator has no role");
    expect(businesses.last.nameIn('kn'), 'Ravi Stores', reason: 'English when there is no Kannada');
    expect(api.requestsTo('/v1/provider/businesses').single.headers['Authorization'], isNotNull);
  });

  test('branches reads API-40.6b in the screen language', () async {
    const path = '/v1/provider/businesses/business%201/branches';
    api.answers[path] = (_) => {
      'items': [
        branchJson(
          nameKn: 'ಇಂದಿರಾನಗರ',
          locationReview: {'reason': 'staff only'},
          isLocationApproximate: true,
          liveStatus: {'status': 'BUSY', 'expiresAt': '2026-12-20T12:00:00Z', 'isCurrent': true},
        ),
        branchJson(id: 'branch-2', localityName: null, isLocationApproximate: null),
      ],
    };

    final branches = await provider.branches('business 1', 'kn');

    expect(api.requestsTo(path).single.queryParameters, {'lang': 'kn'});
    final first = branches.first;
    expect(first.nameIn('kn'), 'ಇಂದಿರಾನಗರ');
    expect(first.nameIn('en'), 'Indiranagar');
    expect(first.isLocationWaiting, isTrue, reason: 'whether staff check it, never why');
    expect(first.liveStatus?.status, 'BUSY');
    expect(first.liveStatus?.expiresAt, DateTime.utc(2026, 12, 20, 12));
    expect(first.liveStatus?.isCurrent, isTrue);
    expect(branches.last.liveStatus, isNull);
    expect(branches.last.isLocationWaiting, isFalse);
    expect(first.isLocationApproximate, isTrue);
    expect(branches.last.isLocationApproximate, isFalse, reason: 'the API of the release before');
    expect(branches.last.localityName, isNull);
  });

  test('myClaims reads one page of API-40.21', () async {
    api.answers['/v1/provider/claims'] = (_) => {
      'items': [claimJson(status: 'INFO_REQUESTED', businessId: 'business-9')],
    };

    final claims = await provider.myClaims();

    expect(api.requestsTo('/v1/provider/claims').single.queryParameters, {'limit': '50'});
    expect(claims.single.id, 'claim-1');
    expect(claims.single.status, 'INFO_REQUESTED');
    expect(claims.single.businessId, 'business-9');
  });

  test('myClaims reads every page, so an open claim behind closed ones is found', () async {
    api.answers['/v1/provider/claims'] = (request) => switch (request.queryParameters['cursor']) {
      null => {
        'items': [claimJson(id: 'closed', status: 'WITHDRAWN')],
        'nextCursor': 'page-2',
      },
      _ => {
        'items': [claimJson(id: 'open', status: 'INFO_REQUESTED')],
        'nextCursor': null,
      },
    };

    final claims = await provider.myClaims();

    expect(claims.map((claim) => claim.id), ['closed', 'open']);
    expect(api.requestsTo('/v1/provider/claims').last.queryParameters, {
      'limit': '50',
      'cursor': 'page-2',
    });
  });

  test('myClaims stops after 10 pages', () async {
    var page = 0;
    api.answers['/v1/provider/claims'] = (_) => {
      'items': [claimJson(id: 'claim-${page++}')],
      'nextCursor': 'more',
    };

    final claims = await provider.myClaims();

    expect(claims, hasLength(10));
  });

  group('liveStatusOptions', () {
    test('reads the durations and the default', () async {
      api.answers['/v1/provider/live-status-options'] = (_) => optionsJson;

      final options = await provider.liveStatusOptions();

      expect(options.durationsHours, [1, 2, 4, 8, 12, 24]);
      expect(options.defaultHours, 4);
      expect(options.askAfterMinutes, 15);
    });

    test('refuses a default that is not one of the durations', () async {
      api.answers['/v1/provider/live-status-options'] = (_) => {
        ...optionsJson,
        'durationsHours': [1, 2],
      };

      await expectLater(provider.liveStatusOptions(), throwsA(isA<ApiProblem>()));
    });
  });

  group('API-40.12', () {
    const path = '/v1/provider/branches/branch-1/live-status';
    const saved = {'status': 'BUSY', 'expiresAt': '2026-12-20T14:00:00Z'};

    test('a tap sends its key and no If-Match: the last tap wins (architect F3)', () async {
      api.answers[path] = (_) => saved;

      final answer = await provider.setLiveStatus('branch-1', 'BUSY', 2, idempotencyKey: 'key-1');

      final request = api.requestsTo(path).single;
      expect(request.method, 'PUT');
      expect(request.data, {'status': 'BUSY', 'durationHours': 2});
      expect(request.headers['Idempotency-Key'], 'key-1');
      expect(request.headers.containsKey('If-Match'), isFalse);
      expect(request.headers['Authorization'], isNotNull, reason: 'the extra header joins it');
      expect(answer.status, 'BUSY');
      expect(answer.expiresAt, DateTime.utc(2026, 12, 20, 14));
    });

    test('"Until closing" is sent as until: CLOSING (DEC-054 item 2)', () async {
      api.answers[path] = (_) => saved;

      await provider.setLiveStatus('branch-1', 'BUSY', null, idempotencyKey: 'key-1');

      expect(api.requestsTo(path).single.data, {'status': 'BUSY', 'until': 'CLOSING'});
    });

    test('every tap gets a new key (API-03)', () {
      expect(provider.newIdempotencyKey(), isNot(provider.newIdempotencyKey()));
    });

    test('a queued change sends its first body, its key and its tag as If-Match (§9.3)', () async {
      api.answers[path] = (_) => saved;

      await provider.sendQueued(queuedChange(idempotencyKey: 'key-7', liveStatusTag: 'sAbC'));

      final request = api.requestsTo(path).single;
      expect(request.data, {'status': 'BUSY', 'durationHours': 2});
      expect(request.headers['Idempotency-Key'], 'key-7');
      expect(request.headers['If-Match'], '"sAbC"');
    });

    test('a clear is the DELETE', () async {
      api.answers[path] = (_) => const FakeResponse(204);

      await provider.clearLiveStatus('branch-1');

      expect(api.requestsTo(path).single.method, 'DELETE');
    });
  });

  group("API-40.10's weekly hours", () {
    const path = '/v1/provider/branches/branch-1/hours';

    test('every interval is sent over the version read, and the new version is read', () async {
      api.answers[path] = (_) => {'id': 'branch-1', 'version': 8};

      final version = await provider.setHours('branch-1', 7, const [
        WeeklyInterval(scheduleKind: 'OPENING', dayOfWeek: 1, opensAt: '09:00', closesAt: '13:00'),
        WeeklyInterval(
          scheduleKind: 'EMERGENCY',
          dayOfWeek: 7,
          opensAt: '22:00',
          closesAt: '02:00',
        ),
      ]);

      final request = api.requestsTo(path).single;
      expect(request.method, 'PUT');
      expect(request.headers['If-Match'], '"7"');
      expect(request.data, {
        'regular': [
          intervalJson(1, '09:00', '13:00'),
          intervalJson(7, '22:00', '02:00', kind: 'EMERGENCY'),
        ],
      });
      expect(version, 8);
    });
  });

  group('the schedule read (design §9.2 item 4)', () {
    const path = '/v1/provider/branches/branch-1/schedule';

    test('reads the live status, its tag and when "Until closing" would end', () async {
      api.answers[path] = (_) => scheduleJson(
        liveStatus: {
          'status': 'BUSY',
          'setAt': '2026-12-20T05:00:00Z',
          'expiresAt': '2026-12-20T07:00:00Z',
          'isCurrent': true,
        },
        liveStatusTag: 'sAbC',
        version: 5,
        regularHours: [intervalJson(2, '21:00', '24:00', kind: 'SERVICE')],
      );

      final schedule = await provider.branchSchedule('branch-1');

      expect(schedule.branchId, 'branch-1');
      expect(schedule.nameIn('kn'), 'Indiranagar', reason: 'no Kannada name: the English one');
      expect(schedule.liveStatus?.expiresAt, DateTime.utc(2026, 12, 20, 7));
      expect(schedule.liveStatusTag, 'sAbC');
      expect(schedule.isOpenNow, isTrue);
      expect(schedule.untilClosingEndsAt, DateTime.utc(2026, 12, 20, 15, 30));
      expect(schedule.version, 5);
      final interval = schedule.regularHours.single;
      expect(
        (interval.scheduleKind, interval.dayOfWeek, interval.opensAt, interval.closesAt),
        ('SERVICE', 2, '21:00', '24:00'),
      );
    });

    test('a branch closed now, or without hours, has no "Until closing"', () async {
      api.answers[path] = (_) =>
          scheduleJson(nameKn: 'ಇಂದಿರಾನಗರ', isOpenNow: null, untilClosingEndsAt: null);

      final schedule = await provider.branchSchedule('branch-1');

      expect(schedule.nameIn('kn'), 'ಇಂದಿರಾನಗರ');
      expect(schedule.liveStatus, isNull);
      expect(schedule.isOpenNow, isNull);
      expect(schedule.untilClosingEndsAt, isNull);
    });
  });

  test('a write refused while another account signs in is not sent again as it (m1 S-1)', () async {
    const path = '/v1/provider/branches/branch-1/live-status';
    api.answers[path] = (_) async {
      api.userId = 'user-2';
      await container.read(sessionProvider.notifier).signInWithCode('challenge-2', '123456');
      return const FakeResponse(401, {'code': 'unauthenticated'});
    };

    await expectLater(
      provider.setLiveStatus('branch-1', 'BUSY', 2, idempotencyKey: 'key-1'),
      throwsA(isA<ApiProblem>().having((problem) => problem.status, 'status', 401)),
    );

    expect(api.requestsTo(path), hasLength(1), reason: "never with user-2's token");
    expect(container.read(sessionProvider).account?.id, 'user-2');
  });

  test(
    'a call whose token refresh ends in another account is not sent (m1 S-1 follow-up)',
    () async {
      // A token this short is never fresh: the next call refreshes it first.
      api.accessLifetime = const Duration(seconds: 10);
      await container.read(sessionProvider.notifier).refresh();
      api.userId = 'user-2';

      await expectLater(
        provider.myBusinesses(),
        throwsA(isA<ApiProblem>().having((problem) => problem.status, 'status', 401)),
      );

      expect(api.requestsTo('/v1/provider/businesses'), isEmpty, reason: "never as user-2's call");
      expect(container.read(sessionProvider).account?.id, 'user-2');
    },
  );

  test('an answer it cannot read fails with an ApiProblem', () async {
    api.answers['/v1/provider/businesses'] = (_) => {
      'items': [
        {'id': 'business-1'},
      ],
    };

    await expectLater(provider.myBusinesses(), throwsA(isA<ApiProblem>()));
  });

  test(
    'the session carries whether provider mode opens for a draft or claim (ARC-07.7.1)',
    () async {
      expect(container.read(sessionProvider).account?.hasProviderOnboarding, isFalse);

      api.hasProviderOnboarding = true;
      await container.read(sessionProvider.notifier).refresh();

      expect(container.read(sessionProvider).account?.hasProviderOnboarding, isTrue);
    },
  );
}
