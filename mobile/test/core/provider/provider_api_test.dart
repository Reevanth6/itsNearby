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
    await container.read(sessionProvider.notifier).verifyCode('challenge-1', '123456');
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
          liveStatus: {'status': 'BUSY', 'expiresAt': '2026-12-20T12:00:00Z', 'isCurrent': true},
        ),
        branchJson(id: 'branch-2', localityName: null),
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

      expect(options.durationsHours, [1, 2, 4]);
      expect(options.defaultHours, 2);
    });

    test('refuses a default that is not one of the durations', () async {
      api.answers['/v1/provider/live-status-options'] = (_) => {
        'durationsHours': [1, 4],
        'defaultHours': 2,
      };

      await expectLater(provider.liveStatusOptions(), throwsA(isA<ApiProblem>()));
    });
  });

  test('setLiveStatus sends API-40.12 with a new Idempotency-Key a tap (API-03)', () async {
    const path = '/v1/provider/branches/branch-1/live-status';
    api.answers[path] = (_) => {'status': 'BUSY', 'expiresAt': '2026-12-20T14:00:00Z'};

    final saved = await provider.setLiveStatus('branch-1', 'BUSY', 2);
    await provider.setLiveStatus('branch-1', 'BUSY', 2);

    final requests = api.requestsTo(path);
    expect(requests.first.method, 'PUT');
    expect(requests.first.data, {'status': 'BUSY', 'durationHours': 2});
    final keys = {for (final request in requests) request.headers['Idempotency-Key']};
    expect(keys, hasLength(2), reason: 'two taps are two changes');
    expect(requests.first.headers['Authorization'], isNotNull, reason: 'the extra header joins it');
    expect(saved.status, 'BUSY');
    expect(saved.expiresAt, DateTime.utc(2026, 12, 20, 14));
  });

  test('a write refused while another account signs in is not sent again as it (m1 S-1)', () async {
    const path = '/v1/provider/branches/branch-1/live-status';
    api.answers[path] = (_) async {
      api.userId = 'user-2';
      await container.read(sessionProvider.notifier).verifyCode('challenge-2', '123456');
      return const FakeResponse(401, {'code': 'unauthenticated'});
    };

    await expectLater(
      provider.setLiveStatus('branch-1', 'BUSY', 2),
      throwsA(isA<ApiProblem>().having((problem) => problem.status, 'status', 401)),
    );

    expect(api.requestsTo(path), hasLength(1), reason: "never with user-2's token");
    expect(container.read(sessionProvider).account?.id, 'user-2');
  });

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
