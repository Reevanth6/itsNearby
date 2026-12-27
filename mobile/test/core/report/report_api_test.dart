import 'dart:io' show SocketException;

import 'package:dio/dio.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/report/report.dart';
import 'package:itsnearby/core/report/report_api.dart';
import 'package:itsnearby/core/session.dart';
import 'package:itsnearby/core/session_store.dart';

import '../../support/identity_api.dart';
import '../../support/test_app.dart';

const _path = '/v1/reports';

/// API-70.7 (ST-071 design §3, §4): what a report sends, and what each answer means.
void main() {
  TestWidgetsFlutterBinding.ensureInitialized();
  final now = DateTime.utc(2026, 12, 26, 6);
  late FakeIdentityApi api;

  setUp(() {
    FlutterSecureStorage.setMockInitialValues({SecureSessionStore.deviceIdKey: 'sign-in-device'});
    api = FakeIdentityApi(() => now);
    api.answers[_path] = (_) => const FakeResponse(202, {'isShopAsked': true});
  });

  test('goes as a guest, with an id made for reports alone, whoever is signed in', () async {
    final container = testContainer(
      api.adapter,
      store: FakeSessionStore(refreshToken: 'refresh-0'),
      clock: () => now,
    );
    addTearDown(container.dispose);
    await container.read(sessionProvider.notifier).accessToken();
    final reports = container.read(reportApiProvider);

    final answer = await reports.send('branch-1', ReportReason.wrongPhone, details: '98450 12345');
    await reports.send('branch-1', ReportReason.wrongPrice, offerId: 'offer-1');

    expect(answer, isA<ReportTaken>().having((taken) => taken.isShopAsked, 'isShopAsked', isTrue));
    final [first, second] = api.requestsTo(_path);
    expect(first.data, {'branchId': 'branch-1', 'reason': 'WRONG_PHONE', 'details': '98450 12345'});
    expect(second.data, {'branchId': 'branch-1', 'offerId': 'offer-1', 'reason': 'WRONG_PRICE'});
    expect(first.headers.keys.map((name) => name.toLowerCase()), isNot(contains('authorization')));
    final deviceId = first.headers['X-Device-Id'];
    expect(deviceId, matches(RegExp(r'^[0-9a-f]{32}$')));
    expect(second.headers['X-Device-Id'], deviceId);
    expect(await const FlutterSecureStorage().read(key: reportDeviceIdKey), deviceId);
  });

  test('each answer means one thing', () async {
    final container = testContainer(api.adapter, clock: () => now);
    addTearDown(container.dispose);
    Future<ReportAnswer> sent(Object? answer) {
      api.answers[_path] = (_) => answer is Exception ? throw answer : answer;
      return container.read(reportApiProvider).send('branch-1', ReportReason.wrongPhone);
    }

    final notAsked = isA<ReportTaken>().having((taken) => taken.isShopAsked, 'asked', isFalse);
    expect(await sent(const FakeResponse(202, {'isShopAsked': false})), notAsked);
    expect(await sent(const FakeResponse.page(200, '<html></html>')), notAsked);
    expect(await sent(problem(404, 'not_found')), isA<ReportTargetGone>());
    expect(await sent(problem(429, 'rate_limited')), isA<ReportLimited>());
    expect(await sent(problem(500, 'internal')), isA<ReportFailed>());
    expect(
      await sent(
        DioException.connectionError(
          requestOptions: RequestOptions(path: _path),
          reason: 'offline',
          error: const SocketException('offline'),
        ),
      ),
      isA<ReportOffline>(),
    );
  });
}
