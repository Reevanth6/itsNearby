import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_problem.dart';
import 'package:itsnearby/core/provider/evidence_api.dart';
import 'package:itsnearby/core/provider/evidence_file.dart';
import 'package:itsnearby/core/provider/provider_models.dart';
import 'package:itsnearby/core/session.dart';

import '../../features/provider/provider_fixtures.dart';
import '../../support/identity_api.dart';
import '../../support/test_app.dart';

// The calls that take a claim file to the claim, and the reply (ST-054 m3b, design §9.8;
// API-60.1 to API-60.3, API-40.19, API-40.19b, API-40.22).

Map<String, Object?> ticketJson({String method = 'PUT'}) => {
  'mediaId': 'media-1',
  'upload': {
    'url': 'http://localhost:9000/evidence/media-1?X-Amz-Signature=abc',
    'method': method,
    'headers': {'Content-Type': 'application/pdf', 'x-amz-meta-sha': 'none'},
    'expiresAt': '2026-12-21T07:00:00Z',
  },
};

void main() {
  late FakeIdentityApi api;
  late ProviderContainer container;
  late EvidenceApi evidence;

  setUp(() async {
    api = FakeIdentityApi(DateTime.now);
    container = testContainer(api.adapter);
    addTearDown(container.dispose);
    await container.read(sessionProvider.notifier).signInWithCode('challenge-1', '123456');
    evidence = container.read(evidenceApiProvider);
  });

  group('API-60.1', () {
    const path = '/v1/media/uploads';

    test(
      "asks for a claim file's ticket with the rights box and the file's key (S-32, S-51)",
      () async {
        api.answers[path] = (_) => ticketJson();

        final ticket = await evidence.createUpload(
          businessId: 'business-1',
          kind: EvidenceFileKind.pdf,
          sizeBytes: 2048,
          idempotencyKey: 'key-1',
        );

        final request = api.requestsTo(path).single;
        expect(request.method, 'POST');
        expect(request.headers['Idempotency-Key'], 'key-1');
        expect(request.data, {
          'purpose': 'CLAIM_EVIDENCE',
          'businessId': 'business-1',
          'mimeType': 'application/pdf',
          'sizeBytes': 2048,
          'rightsAttestation': true,
        });
        expect(ticket.mediaId, 'media-1');
        expect(ticket.url, Uri.parse('http://localhost:9000/evidence/media-1?X-Amz-Signature=abc'));
        expect(ticket.headers, {'Content-Type': 'application/pdf', 'x-amz-meta-sha': 'none'});
        expect(ticket.expiresAt, DateTime.utc(2026, 12, 21, 7));
      },
    );

    test('a ticket for anything but a PUT is an answer the phone cannot use', () async {
      collectReportedErrors();
      api.answers[path] = (_) => ticketJson(method: 'POST');

      await expectLater(
        evidence.createUpload(
          businessId: 'business-1',
          kind: EvidenceFileKind.png,
          sizeBytes: 1,
          idempotencyKey: 'key-1',
        ),
        throwsA(isA<ApiProblem>().having((problem) => problem.code, 'code', 'unknown')),
      );
    });
  });

  test('API-60.2 sends the SHA-256 without asking for AI, and gives the scan status', () async {
    const path = '/v1/media/media-1/complete';
    api.answers[path] = (_) => {'id': 'media-1', 'processingStatus': 'UPLOADED'};

    expect(await evidence.completeUpload('media-1', 'ab' * 32), 'UPLOADED');
    expect(api.requestsTo(path).single.data, {'sha256': 'ab' * 32, 'requestAi': false});
  });

  test('API-60.3 reads the scan status, the id as one path segment', () async {
    const path = '/v1/media/a%2Fb';
    api.answers[path] = (_) => {'id': 'a/b', 'processingStatus': 'READY'};

    expect(await evidence.processingStatus('a/b'), 'READY');
    expect(api.requestsTo(path).single.method, 'GET');
  });

  group('API-40.19', () {
    const path = '/v1/provider/claims/claim-1/evidence';

    setUp(() => api.answers[path] = (_) => evidenceJson());

    test('attaches the file as its type', () async {
      await evidence.attachEvidence('claim-1', evidenceType: 'UTILITY_BILL', mediaId: 'media-1');

      expect(api.requestsTo(path).single.data, {
        'evidenceType': 'UTILITY_BILL',
        'mediaAssetId': 'media-1',
      });
    });

    test('a GSTIN goes with it when there is one', () async {
      await evidence.attachEvidence(
        'claim-1',
        evidenceType: 'GST_CERTIFICATE',
        mediaId: 'media-1',
        reference: '29ABCDE1234F1Z5',
      );

      expect(api.requestsTo(path).single.data, {
        'evidenceType': 'GST_CERTIFICATE',
        'mediaAssetId': 'media-1',
        'reference': '29ABCDE1234F1Z5',
      });
    });
  });

  test('API-40.22 sends the note and the files, with no key, and gives the claim', () async {
    const path = '/v1/provider/claims/claim-1/respond';
    api.answers[path] = (_) => claimDetailJson();

    final claim = await evidence.respond('claim-1', 'The bill is attached.', ['evidence-2']);

    final request = api.requestsTo(path).single;
    expect(request.data, {
      'note': 'The bill is attached.',
      'evidenceIds': ['evidence-2'],
    });
    expect(request.headers.containsKey('Idempotency-Key'), isFalse);
    expect(claim.status, 'IN_REVIEW');
  });

  group('API-40.19b (m3c, design §9.9)', () {
    const path = '/v1/provider/claims/claim-1/evidence/evidence%2F2';

    test('removes the file, the id as one path segment, with no key', () async {
      api.answers[path] = (_) => const FakeResponse(204);

      await evidence.removeEvidence('claim-1', 'evidence/2');

      final request = api.requestsTo(path).single;
      expect(request.method, 'DELETE');
      expect(request.headers.containsKey('Idempotency-Key'), isFalse);
    });

    test('a 404 is removed too: a repeat after a lost answer finds it gone', () async {
      api.answers[path] = (_) => const FakeResponse(404, {'code': 'not_found'});

      await evidence.removeEvidence('claim-1', 'evidence/2');

      expect(api.requestsTo(path), hasLength(1));
    });

    for (final status in [403, 409, 422]) {
      test('a $status is a refusal (S-49)', () async {
        api.answers[path] = (_) => FakeResponse(status, const {'code': 'refused'});

        await expectLater(
          evidence.removeEvidence('claim-1', 'evidence/2'),
          throwsA(isA<ApiProblem>().having((problem) => problem.status, 'status', status)),
        );
      });
    }
  });

  group('the claim read for m3b', () {
    ProviderClaim claimOf(Map<String, Object?> json) => ProviderClaim.fromJson(json);

    test('takes the required groups, in order, and when each file was added', () {
      final claim = claimOf(claimDetailJson(evidence: [evidenceJson()]));

      expect([for (final group in claim.requiredEvidence) group.kind], ['DOCUMENT', 'PRESENCE']);
      expect(claim.attachableTypes, [
        'GST_CERTIFICATE',
        'SHOP_ESTABLISHMENT_LICENSE',
        'UTILITY_BILL',
        'STOREFRONT_PHOTO',
      ]);
      expect(claim.evidence.single.createdAt, DateTime.utc(2026, 12, 18, 4, 10));
    });

    test('a reply sends the files added after the latest request only', () {
      final claim = claimOf(
        claimDetailJson(
          status: 'INFO_REQUESTED',
          history: [
            {'status': 'SUBMITTED', 'at': '2026-12-18T04:30:00Z'},
            {'status': 'INFO_REQUESTED', 'at': '2026-12-19T10:00:00Z'},
            {'status': 'IN_REVIEW', 'at': '2026-12-19T12:00:00Z'},
            {'status': 'INFO_REQUESTED', 'at': '2026-12-20T10:00:00Z'},
          ],
          evidence: [
            evidenceJson(id: 'before', createdAt: '2026-12-18T04:10:00Z'),
            evidenceJson(id: 'first-request', createdAt: '2026-12-19T11:00:00Z'),
            evidenceJson(id: 'at-request', createdAt: '2026-12-20T10:00:00Z'),
            evidenceJson(id: 'after', createdAt: '2026-12-20T11:00:00Z'),
          ],
        ),
      );

      expect(claim.newFiles, ['after']);
    });

    test('ST-093: an appeal sends the files added after the latest rejection, while it can go', () {
      ProviderClaim rejected({required bool isAppealable}) => claimOf(
        claimDetailJson(
          status: 'REJECTED',
          isAppealable: isAppealable,
          history: [
            {'status': 'INFO_REQUESTED', 'at': '2026-12-18T10:00:00Z'},
            {'status': 'REJECTED', 'at': '2026-12-19T10:00:00Z'},
            {'status': 'APPEALED', 'at': '2026-12-19T12:00:00Z'},
            {'status': 'REJECTED', 'at': '2026-12-20T10:00:00Z'},
          ],
          evidence: [
            evidenceJson(id: 'reply', createdAt: '2026-12-18T11:00:00Z'),
            evidenceJson(id: 'first-appeal', createdAt: '2026-12-19T11:00:00Z'),
            evidenceJson(id: 'new', createdAt: '2026-12-20T11:00:00Z'),
          ],
        ),
      );

      expect(rejected(isAppealable: true).newFiles, ['new']);
      expect(rejected(isAppealable: true).takesFiles, isTrue);
      expect(rejected(isAppealable: false).newFiles, isEmpty);
      expect(rejected(isAppealable: false).takesFiles, isFalse);
    });

    test('no request in the history, or another status, sends none', () {
      final added = [evidenceJson(createdAt: '2026-12-20T11:00:00Z')];

      expect(
        claimOf(
          claimDetailJson(
            status: 'INFO_REQUESTED',
            evidence: added,
            history: [
              {'status': 'SUBMITTED', 'at': '2026-12-18T04:30:00Z'},
            ],
          ),
        ).newFiles,
        isEmpty,
      );
      expect(
        claimOf(
          claimDetailJson(
            status: 'IN_REVIEW',
            evidence: added,
            history: [
              {'status': 'INFO_REQUESTED', 'at': '2026-12-19T10:00:00Z'},
            ],
          ),
        ).newFiles,
        isEmpty,
      );
    });
  });
}
