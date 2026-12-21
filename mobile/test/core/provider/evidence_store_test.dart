import 'dart:async';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/provider/evidence_api.dart';
import 'package:itsnearby/core/provider/evidence_store.dart';

import 'evidence_fakes.dart';

// The claim file's PUT to the store on its own client (ST-054 m3b, design §9.8 step 4, security
// S-9): no token, only the ticket's headers, no redirect followed, the build's store only.

void main() {
  final now = DateTime.utc(2026, 12, 21, 6, 30);
  final trusted = Uri.parse('http://localhost:9000');
  late FakeStore fake;
  late EvidenceStore store;
  late List<int> progress;

  setUp(() {
    fake = FakeStore();
    progress = [];
    store = EvidenceStore(
      trustedOrigin: trusted,
      newClient: () => Dio()..httpClientAdapter = fake,
      now: () => now,
    );
  });

  UploadTicket ticket({
    String url = 'http://localhost:9000/evidence/media-1?sig=1',
    DateTime? expiresAt,
  }) => UploadTicket(
    mediaId: 'media-1',
    url: Uri.parse(url),
    headers: const {'Content-Type': 'image/jpeg', 'x-amz-meta-owner': 'user-1'},
    expiresAt: expiresAt ?? now.add(const Duration(minutes: 15)),
  );

  final bytes = Uint8List.fromList(List.generate(300, (index) => index % 256));

  Future<PutResult> put(UploadTicket ticket, {CancelToken? cancelToken}) =>
      store.put(ticket, bytes, onProgress: progress.add, cancelToken: cancelToken ?? CancelToken());

  test('the bytes go with only the ticket\'s headers, no token, and never a redirect', () async {
    expect(await put(ticket()), PutResult.uploaded);

    final request = fake.requests.single;
    expect(request.method, 'PUT');
    expect(request.uri, Uri.parse('http://localhost:9000/evidence/media-1?sig=1'));
    expect(request.headers.keys.map((name) => name.toLowerCase()).toSet(), {
      'content-type',
      'x-amz-meta-owner',
      'content-length',
    });
    expect(request.headers.containsKey('Authorization'), isFalse);
    expect(request.headers['content-length'], '300');
    expect((request.followRedirects, request.maxRedirects), (false, 0));
    expect(fake.bodies.single, bytes);
    expect(progress.last, 100);
    expect(fake.closedWithForce, isFalse);
  });

  test('its time is 30 s and a second for every 25 kB', () async {
    expect(putTimeoutFor(0), const Duration(seconds: 30));
    expect(putTimeoutFor(25000), const Duration(seconds: 31));
    expect(putTimeoutFor(10 * 1024 * 1024), const Duration(milliseconds: 30000 + 419431));

    await put(ticket());

    expect(fake.requests.single.sendTimeout, putTimeoutFor(300));
    expect(fake.requests.single.receiveTimeout, putTimeoutFor(300));
  });

  for (final (status, result) in [
    (403, PutResult.expired),
    (302, PutResult.failed),
    (500, PutResult.failed),
    (201, PutResult.failed),
  ]) {
    test('the store answering $status is $result', () async {
      fake.status = status;

      expect(await put(ticket()), result);
      expect(fake.requests, hasLength(1));
    });
  }

  test('a connection that fails is a failed PUT', () async {
    fake.failure = DioExceptionType.connectionError;

    expect(await put(ticket()), PutResult.failed);
  });

  test('a ticket past its time is expired before anything is sent', () async {
    expect(await put(ticket(expiresAt: now)), PutResult.expired);
    expect(fake.requests, isEmpty);
  });

  test('a PUT cancelled before it starts sends nothing', () async {
    expect(await put(ticket(), cancelToken: CancelToken()..cancel()), PutResult.cancelled);
    expect(fake.requests, isEmpty);
  });

  test('a cancel on its way closes the client at once', () async {
    fake.hold = Completer<void>();
    final cancelToken = CancelToken();

    final result = put(ticket(), cancelToken: cancelToken);
    await pumpEventQueue();
    cancelToken.cancel();

    expect(await result, PutResult.cancelled);
    expect(fake.closedWithForce, isTrue);
  });

  group('only the build\'s store is sent to (S-9, ST-053 S-31)', () {
    for (final (description, url) in [
      ('another host', 'http://evil.example:9000/evidence/media-1'),
      ('another port', 'http://localhost:9001/evidence/media-1'),
      ('another scheme', 'https://localhost:9000/evidence/media-1'),
      ('plain http off loopback', 'http://media.itsnearby.example/evidence/media-1'),
      ('a relative URL', '/evidence/media-1'),
    ]) {
      test('$description is refused, and nothing is sent', () async {
        expect(await put(ticket(url: url)), PutResult.refused);
        expect(fake.requests, isEmpty);
      });
    }

    test('another https host is refused, though its scheme is right', () {
      final production = Uri.parse('https://media.itsnearby.example');

      expect(isTrustedUploadUrl(Uri.parse('https://evil.example/a'), production), isFalse);
      expect(
        isTrustedUploadUrl(Uri.parse('https://media.itsnearby.example:8443/a'), production),
        isFalse,
      );
    });

    test('an https store is trusted off loopback; http only on it', () {
      final production = Uri.parse('https://media.itsnearby.example');

      expect(
        isTrustedUploadUrl(Uri.parse('https://media.itsnearby.example/a'), production),
        isTrue,
      );
      expect(
        isTrustedUploadUrl(
          Uri.parse('http://media.itsnearby.example/a'),
          Uri.parse('http://media.itsnearby.example'),
        ),
        isFalse,
      );
      expect(
        isTrustedUploadUrl(
          Uri.parse('http://127.0.0.1:9000/a'),
          Uri.parse('http://127.0.0.1:9000'),
        ),
        isTrue,
      );
      expect(
        isTrustedUploadUrl(Uri.parse('http://[::1]:9000/a'), Uri.parse('http://[::1]:9000')),
        isTrue,
      );
    });
  });
}
