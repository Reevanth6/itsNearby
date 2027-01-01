import 'dart:math';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_problem.dart';
import 'package:itsnearby/core/provider/provider_api.dart';
import 'package:itsnearby/core/session.dart';

import '../../features/provider/provider_fixtures.dart';
import '../../support/identity_api.dart';
import '../../support/test_app.dart';

// API-40.21's claim, its withdrawal and API-40.23's appeal from the phone (ST-054 m3a).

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

  const path = '/v1/provider/claims/claim-1';

  test('the read takes what the claimant may see, oldest step first', () async {
    api.answers[path] = (_) => claimDetailJson(
      status: 'REJECTED',
      evidence: [evidenceJson(hasReference: true)],
      decisionReasonCode: 'MISMATCH',
      decisionNote: 'The name differs.',
      isAppealable: true,
      appealBy: '2027-01-18T04:30:00Z',
    );

    final claim = await provider.claim('claim-1');

    expect(api.requestsTo(path).single.method, 'GET');
    expect((claim.id, claim.status, claim.businessName), ('claim-1', 'REJECTED', 'Ravi Stores'));
    expect((claim.claimType, claim.relationship), ('CLAIM_EXISTING', 'OWNER'));
    expect((claim.decisionReasonCode, claim.decisionNote), ('MISMATCH', 'The name differs.'));
    expect(claim.isAppealable, isTrue);
    expect(claim.appealBy, DateTime.utc(2027, 1, 18, 4, 30));
    expect(claim.respondBy, isNull);
    expect(claim.submitBy, isNull);
    expect([for (final step in claim.history) step.status], ['SUBMITTED', 'REJECTED']);
    final evidence = claim.evidence.single;
    expect(
      (evidence.evidenceType, evidence.status, evidence.hasReference),
      ('GST_CERTIFICATE', 'SUBMITTED', true),
    );
  });

  test('an id is sent as one path segment', () async {
    api.answers['/v1/provider/claims/a%2Fb'] = (_) => claimDetailJson(id: 'a/b');

    expect((await provider.claim('a/b')).id, 'a/b');
  });

  test('a withdrawal posts with its key and reads the claim back', () async {
    api.answers['$path/withdraw'] = (_) => claimDetailJson(status: 'WITHDRAWN');

    final claim = await provider.withdrawClaim('claim-1', idempotencyKey: 'key-1');

    final request = api.requestsTo('$path/withdraw').single;
    expect((request.method, request.headers['Idempotency-Key']), ('POST', 'key-1'));
    expect(request.data, isEmpty);
    expect(claim.status, 'WITHDRAWN');
  });

  test('an appeal posts its reason and its files with its key', () async {
    api.answers['$path/appeals'] = (_) => FakeResponse(201, claimDetailJson(status: 'APPEALED'));

    final claim = await provider.appealClaim(
      'claim-1',
      'My GST certificate shows this name.',
      evidenceIds: ['file-1', 'file-2'],
      idempotencyKey: 'key-2',
    );

    final request = api.requestsTo('$path/appeals').single;
    expect((request.method, request.headers['Idempotency-Key']), ('POST', 'key-2'));
    expect(request.data, {
      'reason': 'My GST certificate shows this name.',
      'evidenceIds': ['file-1', 'file-2'],
    });
    expect(claim.status, 'APPEALED');
  });

  test("another's claim is a 404", () async {
    api.answers[path] = (_) => problem(404, 'not_found');

    await expectLater(
      provider.claim('claim-1'),
      throwsA(isA<ApiProblem>().having((problem) => problem.status, 'status', 404)),
    );
  });

  group('whether a write may have happened (S-68)', () {
    for (final (status, code, mayHave) in [
      (0, 'network', true),
      (500, 'internal', true),
      (503, 'unavailable', true),
      (429, 'rate_limited', true),
      (409, 'idempotency_in_progress', true),
      (409, 'conflict', false),
      (422, 'invalid_state_transition', false),
      (400, 'validation_failed', false),
      (404, 'not_found', false),
    ]) {
      test('$status $code: $mayHave', () {
        expect(ApiProblem(status, code).mayHaveHappened, mayHave);
      });
    }
  });
}
