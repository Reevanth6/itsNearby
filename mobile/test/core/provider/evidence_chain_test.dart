import 'dart:async';

import 'package:crypto/crypto.dart';
import 'package:dio/dio.dart' show CancelToken;
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_problem.dart';
import 'package:itsnearby/core/provider/evidence_chain.dart';
import 'package:itsnearby/core/provider/evidence_file.dart';
import 'package:itsnearby/core/provider/evidence_store.dart';
import 'package:itsnearby/core/provider/pick_cache.dart';

import 'evidence_chain_support.dart';
import 'evidence_fixtures.dart';

// One claim file from the pick to the claim (ST-054 m3b, design §9.8; security S-9, S-51; the
// web's upload-chain.ts): the files that reach it, those refused on the phone, the guard, the wait.

void main() {
  late ChainHarness harness;

  setUp(() async {
    harness = await ChainHarness.create();
    addTearDown(harness.dispose);
  });

  group('a file that reaches the claim', () {
    test(
      'a document photo goes without its location, hashed and sized as sent (DEC-060 item 5)',
      () async {
        final original = standardJpeg();
        expect(containsBytes(original, harness.latitude), isTrue);

        final end = await harness.chain.upload(harness.request(bytes: original, reference: null));

        expect(end, isA<UploadAdded>());
        final sent = harness.store.sent.single;
        expect(containsBytes(sent, harness.latitude), isFalse);
        expect(harness.api.ticketSizes.single, sent.length);
        expect(harness.api.ticketKinds.single, EvidenceFileKind.jpeg);
        expect(harness.api.ticketKeys.single, 'ticket-key');
        expect(harness.api.hashes.single, sha256.convert(sent).toString());
        expect(harness.api.attached.single, ('claim-1', 'UTILITY_BILL', 'media-1', null));
        expect(harness.api.calls, ['ticket', 'complete media-1', 'attach media-1']);
        expect(harness.stages, [
          'preparing 0',
          'uploading 0',
          'uploading 50',
          'uploading 100',
          'checking 100',
        ]);
      },
    );

    test('a storefront photo keeps its geotag: it is evidence (PROV-02.2, S-8)', () async {
      final original = standardJpeg();

      await harness.chain.upload(
        harness.request(evidenceType: storefrontPhotoType, bytes: original),
      );

      expect(harness.store.sent.single, original);
    });

    test('a work photo leaves its geotag behind: it would show a home (ST-120)', () async {
      final original = standardJpeg();
      expect(containsBytes(original, harness.latitude), isTrue);

      await harness.chain.upload(harness.request(evidenceType: workPhotoType, bytes: original));

      expect(containsBytes(harness.store.sent.single, harness.latitude), isFalse);
      expect(harness.api.attached.single.$2, 'WORK_PHOTO');
    });

    test('a PDF goes as it is, with its GSTIN', () async {
      await harness.chain.upload(
        harness.request(
          evidenceType: 'GST_CERTIFICATE',
          bytes: harness.pdf,
          reference: '29ABCDE1234F1Z5',
        ),
      );

      expect(harness.store.sent.single, harness.pdf);
      expect(harness.api.ticketKinds.single, EvidenceFileKind.pdf);
      expect(harness.api.attached.single.$4, '29ABCDE1234F1Z5');
    });

    test('a ticket that expired is asked for once more, with a new key (A3)', () async {
      harness.store.results.add(PutResult.expired);
      harness.api.tickets
        ..add(() => FakeEvidenceApi.ticket('media-1'))
        ..add(() => FakeEvidenceApi.ticket('media-2'));

      expect(await harness.chain.upload(harness.request()), isA<UploadAdded>());
      expect(harness.api.ticketKeys, ['ticket-key', 'new-key-1']);
      expect(harness.store.sentTo, ['media-1', 'media-2']);
      expect(harness.api.calls.last, 'attach media-2');
    });

    test('a scan still on its way is asked at 1 s, 2 s, 4 s, then every 5 s (A8)', () async {
      harness.api.completed = () => 'UPLOADED';
      harness.api.statuses
        ..add(() => 'UPLOADED')
        ..add(() => throw ApiProblem.network)
        ..add(() => 'UPLOADED')
        ..add(() => 'READY');

      expect(await harness.chain.upload(harness.request()), isA<UploadAdded>());
      expect(harness.waits, const [
        Duration(seconds: 1),
        Duration(seconds: 2),
        Duration(seconds: 4),
        Duration(seconds: 5),
      ]);
    });
  });

  group('refused on the phone, before anything is asked (S-35)', () {
    test('an empty file and one over 10 MB are too big', () async {
      for (final bytes in [<int>[], List.filled(evidenceMaxBytes + 1, 0)]) {
        expect(
          (await harness.chain.upload(harness.request(bytes: bytes)) as UploadRefused).problem,
          UploadProblem.tooBig,
        );
      }
      expect(harness.api.calls, isEmpty);
    });

    test('bytes that are no PDF, JPG or PNG are the wrong type, whatever the name says', () async {
      final notAFile = asciiBytes('GIF89a, named bill.pdf');

      expect(
        (await harness.chain.upload(harness.request(bytes: notAFile)) as UploadRefused).problem,
        UploadProblem.wrongType,
      );
      expect(
        (await harness.chain.upload(
          harness.request(evidenceType: storefrontPhotoType, bytes: notAFile),
        ) as UploadRefused).problem,
        UploadProblem.wrongTypePhoto,
      );
      for (final photo in [storefrontPhotoType, workPhotoType]) {
        expect(
          (await harness.chain.upload(
            harness.request(evidenceType: photo, bytes: harness.pdf),
          ) as UploadRefused).problem,
          UploadProblem.wrongTypePhoto,
          reason: photo,
        );
      }
      expect(harness.api.calls, isEmpty);
    });

    test("a photo that can't be walked to its end can't be used", () async {
      final cut = jpegOf([
        jfifSegment,
        exifSegment(tiffBlock()),
        tablesSegment,
        scanData,
      ], hasEnd: false);

      expect(
        (await harness.chain.upload(harness.request(bytes: cut)) as UploadRefused).problem,
        UploadProblem.blocked,
      );
      expect(harness.api.calls, isEmpty);
    });
  });

  group('the guard (S-3, CS-42)', () {
    test('another account signed in while the ticket was asked for: nothing is sent', () async {
      harness.api.tickets.add(() {
        harness.signedIn = 'user-2';
        throw const ApiProblem(401, 'unauthenticated');
      });

      expect(await harness.chain.upload(harness.request()), isA<UploadSignedOut>());
      expect(harness.store.sent, isEmpty);
    });

    test('a switch while the ticket was given: no byte is sent (S-18)', () async {
      harness.api.tickets.add(() {
        harness.signedIn = 'user-2';
        return FakeEvidenceApi.ticket('media-1');
      });

      expect(await harness.chain.upload(harness.request()), isA<UploadSignedOut>());
      expect(harness.store.sent, isEmpty);
    });

    test('a switch while the bytes were sent: nothing is completed (S-18)', () async {
      harness.store.onPut = () => harness.signedIn = 'user-2';

      expect(await harness.chain.upload(harness.request()), isA<UploadSignedOut>());
      expect(harness.api.calls, ['ticket']);
    });

    test('a sign-out while an expired ticket was used: no second ticket (S-18)', () async {
      harness.store.results.add(PutResult.expired);
      harness.store.onPut = () => harness.signedIn = null;

      expect(await harness.chain.upload(harness.request()), isA<UploadSignedOut>());
      expect(harness.api.calls, ['ticket']);
    });

    test('a sign-out while the scan runs: nothing is attached', () async {
      harness.api.completed = () => 'UPLOADED';
      harness.api.statuses.add(() {
        harness.signedIn = null;
        return 'READY';
      });

      expect(await harness.chain.upload(harness.request()), isA<UploadSignedOut>());
      expect(harness.api.attached, isEmpty);
    });

    test('a sign-out between the polls stops before the next one', () async {
      harness.api.completed = () {
        harness.signedIn = null;
        return 'UPLOADED';
      };

      expect(await harness.chain.upload(harness.request()), isA<UploadSignedOut>());
      expect(harness.api.calls.where((call) => call.startsWith('status')), isEmpty);
    });

    test('a sign-out while the file was read: no ticket is asked for', () async {
      final signedOutChain = EvidenceChain(
        api: harness.api,
        store: harness.store,
        pickCache: PickCache(() async => harness.folder),
        userId: 'user-1',
        signedInUserId: () => null,
        newKey: () => 'key',
        cancelToken: harness.cancelToken,
        onStage: (_, _) {},
      );

      expect(await signedOutChain.upload(harness.request()), isA<UploadSignedOut>());
      expect(harness.api.calls, isEmpty);
    });

    test('a cancel while completing ends as cancelled, whatever the call says', () async {
      harness.api.completed = () {
        harness.cancelToken.cancel();
        throw ApiProblem.unknown;
      };

      expect(await harness.chain.upload(harness.request()), isA<UploadCancelled>());
      expect(harness.api.attached, isEmpty);
    });

    test('a cancel while the ticket was asked for, and while the attach ran', () async {
      harness.api.tickets.add(() {
        harness.cancelToken.cancel();
        throw ApiProblem.unknown;
      });
      expect(await harness.chain.upload(harness.request()), isA<UploadCancelled>());
    });

    test('a cancel during a poll that failed ends as cancelled', () async {
      harness.api.completed = () => 'UPLOADED';
      harness.api.statuses.add(() {
        harness.cancelToken.cancel();
        throw ApiProblem.network;
      });

      expect(await harness.chain.upload(harness.request()), isA<UploadCancelled>());
    });

    test('a cancel during the attach ends as cancelled', () async {
      harness.api.attach = () {
        harness.cancelToken.cancel();
        throw ApiProblem.unknown;
      };

      expect(await harness.chain.upload(harness.request()), isA<UploadCancelled>());
    });
  });

  // testWidgets: its fake clock, and it fails when a timer is left pending at the end.
  group('the cancellable wait', () {
    testWidgets('ends after its delay', (tester) async {
      var isDone = false;
      unawaited(
        cancellableWait(const Duration(seconds: 5), CancelToken()).then((_) => isDone = true),
      );

      await tester.pump(const Duration(seconds: 4));
      expect(isDone, isFalse);
      await tester.pump(const Duration(seconds: 1));
      expect(isDone, isTrue);
    });

    testWidgets('ends at once on a cancel, its timer stopped', (tester) async {
      final token = CancelToken();
      var isDone = false;
      unawaited(cancellableWait(const Duration(hours: 1), token).then((_) => isDone = true));

      token.cancel();
      await tester.pump();

      expect(isDone, isTrue);
    });

    testWidgets('a token already cancelled waits for nothing', (tester) async {
      var isDone = false;
      unawaited(
        cancellableWait(
          const Duration(hours: 1),
          CancelToken()..cancel(),
        ).then((_) => isDone = true),
      );

      await tester.pump();

      expect(isDone, isTrue);
    });
  });
}
