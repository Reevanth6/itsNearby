import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_problem.dart';
import 'package:itsnearby/core/provider/evidence_chain.dart';
import 'package:itsnearby/core/provider/evidence_store.dart';

import '../../support/test_app.dart';
import 'evidence_chain_support.dart';

// How the chain for one claim file ends at each call (ST-054 m3b, design §9.8; ST-053 §27.3,
// §28.1 A3, A8): API-60.1's refusals, the PUT, the scan and the attach.

void main() {
  late ChainHarness harness;

  setUp(() async {
    harness = await ChainHarness.create();
    addTearDown(harness.dispose);
  });

  group("API-60.1's refusals", () {
    for (final (status, code, evidenceType, ending) in [
      (429, 'rate_limited', 'UTILITY_BILL', const UploadRefused(UploadProblem.dailyLimit)),
      (413, 'payload_too_large', 'UTILITY_BILL', const UploadRefused(UploadProblem.tooBig)),
      (415, 'unsupported_media_type', 'UTILITY_BILL', const UploadRefused(UploadProblem.wrongType)),
      (
        415,
        'unsupported_media_type',
        storefrontPhotoType,
        const UploadRefused(UploadProblem.wrongTypePhoto),
      ),
      (401, 'unauthenticated', 'UTILITY_BILL', const UploadSignedOut()),
      (0, 'network', 'UTILITY_BILL', const UploadRefused(UploadProblem.connectionLost)),
      (500, 'unknown', 'UTILITY_BILL', const UploadRefused(UploadProblem.failed)),
    ]) {
      test('$status $code for $evidenceType ends as $ending', () async {
        harness.api.tickets.add(() => throw ApiProblem(status, code));

        expect(
          describe(await harness.chain.upload(harness.request(evidenceType: evidenceType))),
          describe(ending),
        );
        expect(harness.store.sent, isEmpty);
      });
    }
  });

  group("the PUT's endings", () {
    for (final (results, ending) in [
      ([PutResult.failed], const UploadRefused(UploadProblem.connectionLost)),
      ([PutResult.refused], const UploadRefused(UploadProblem.failed)),
      ([PutResult.cancelled], const UploadCancelled()),
      ([PutResult.expired, PutResult.expired], const UploadRefused(UploadProblem.failed)),
    ]) {
      test('$results ends as $ending, and nothing is completed', () async {
        harness.store.results.addAll(results);

        expect(describe(await harness.chain.upload(harness.request())), describe(ending));
        expect(harness.api.calls.where((call) => call.startsWith('complete')), isEmpty);
      });
    }
  });

  group("the scan's endings", () {
    for (final (status, problem) in [
      ('BLOCKED', UploadProblem.blocked),
      ('FAILED', UploadProblem.failed),
    ]) {
      test('$status from API-60.2 ends as $problem, never attached', () async {
        harness.api.completed = () => status;

        expect((await harness.chain.upload(harness.request()) as UploadRefused).problem, problem);
        expect(harness.api.attached, isEmpty);
      });

      test('$status from API-60.3 ends as $problem', () async {
        harness.api.completed = () => 'UPLOADED';
        harness.api.statuses.add(() => status);

        expect((await harness.chain.upload(harness.request()) as UploadRefused).problem, problem);
      });
    }

    test('API-60.2 failing ends as its problem', () async {
      harness.api.completed = () => throw ApiProblem.network;

      expect(
        (await harness.chain.upload(harness.request()) as UploadRefused).problem,
        UploadProblem.connectionLost,
      );
    });

    test('a purged file (404) on API-60.3 fails; a 401 is a sign-out', () async {
      harness.api.completed = () => 'UPLOADED';
      harness.api.statuses.add(() => throw const ApiProblem(404, 'not_found'));
      expect(
        (await harness.chain.upload(harness.request()) as UploadRefused).problem,
        UploadProblem.failed,
      );

      harness.api.statuses.add(() => throw const ApiProblem(401, 'unauthenticated'));
      expect(await harness.chain.upload(harness.request()), isA<UploadSignedOut>());
    });

    test('after 2 minutes it is still checking, with the file kept for Refresh', () async {
      harness.api.completed = () => 'UPLOADED';

      final end = await harness.chain.upload(harness.request());

      expect((end as UploadStillChecking).mediaId, 'media-1');
      expect(
        harness.waits.fold(Duration.zero, (total, wait) => total + wait),
        const Duration(seconds: 122),
      );
      expect(harness.waits, hasLength(26));
      expect(harness.api.attached, isEmpty);
    });

    test('Refresh asks again, then attaches', () async {
      harness.api.statuses.add(() => 'READY');

      final end = await harness.chain.resume(harness.request(), 'media-9');

      expect(end, isA<UploadAdded>());
      expect(harness.stages, ['checking 100']);
      expect(harness.api.calls, ['status media-9', 'attach media-9']);
    });

    test('Refresh that is still checking says so again', () async {
      final end = await harness.chain.resume(harness.request(), 'media-9');

      expect((end as UploadStillChecking).mediaId, 'media-9');
    });
  });

  test("a copy that can't be read can't be used, and its path isn't reported (S-19)", () async {
    final reported = collectReportedErrors();
    final request = harness.request();
    File(request.path).deleteSync();

    expect(describe(await harness.chain.upload(request)), 'refused blocked');
    expect(harness.api.calls, isEmpty);
    expect(reported, isEmpty);
  });

  group("the attach's endings (§27.3)", () {
    for (final (status, ending) in [
      (409, const UploadClaimChanged()),
      (422, const UploadClaimChanged()),
      (404, const UploadClaimChanged()),
      (401, const UploadSignedOut()),
      (0, const UploadRefused(UploadProblem.connectionLost)),
      (500, const UploadRefused(UploadProblem.failed)),
    ]) {
      test('$status ends as $ending', () async {
        harness.api.attach = () => throw ApiProblem(status, status == 0 ? 'network' : 'conflict');

        expect(describe(await harness.chain.upload(harness.request())), describe(ending));
      });
    }

    test('an answer the phone could not read is a failure, not a lost connection', () async {
      harness.api.attach = () => throw ApiProblem.unknown;

      expect(
        (await harness.chain.upload(harness.request()) as UploadRefused).problem,
        UploadProblem.failed,
      );
    });
  });
}
