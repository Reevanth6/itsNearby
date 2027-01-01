import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/provider/shop_report.dart';
import 'package:itsnearby/core/session.dart';
import 'package:itsnearby/features/provider/status/status_length.dart';
import 'package:itsnearby/features/provider/today/today_providers.dart';

import '../../support/identity_api.dart';
import '../../support/test_app.dart';

void main() {
  late FakeIdentityApi api;
  late ProviderContainer container;

  setUp(() async {
    api = FakeIdentityApi(DateTime.now);
    container = testContainer(api.adapter);
    addTearDown(container.dispose);
    await container.read(sessionProvider.notifier).signInWithCode('challenge-1', '123456');
  });

  test('the chosen business and branch are forgotten when the account changes (S-3)', () async {
    container.read(todaySelectionProvider.notifier)
      ..chooseBusiness('business-2')
      ..chooseBranch('branch-2');
    expect(container.read(todaySelectionProvider), (
      businessId: 'business-2',
      branchId: 'branch-2',
    ));

    container.read(todaySelectionProvider.notifier).forgetBranch();
    expect(container.read(todaySelectionProvider), (businessId: 'business-2', branchId: null));

    api.userId = 'user-2';
    await container.read(sessionProvider.notifier).signInWithCode('challenge-2', '123456');

    expect(container.read(todaySelectionProvider), (businessId: null, branchId: null));
  });

  test('so is the length chosen for the next status', () async {
    final chosen = container.listen(chosenStatusLengthProvider('branch-1'), (_, _) {});
    container
        .read(chosenStatusLengthProvider('branch-1').notifier)
        .choose(const StatusLength.ofHours(2));
    expect(chosen.read()?.hours, 2);
    expect(container.read(chosenStatusLengthProvider('branch-2')), isNull);

    api.userId = 'user-2';
    await container.read(sessionProvider.notifier).signInWithCode('challenge-2', '123456');

    expect(chosen.read(), isNull);
  });

  test("one account's reports are never read as another's, not even while its own come", () async {
    Map<String, Object?> answerOf(String id) => {
      'items': [
        {
          'id': id,
          'branchId': 'branch-1',
          'offer': null,
          'reason': 'WRONG_PHONE',
          'people': 1,
          'lastReportedOn': '2026-12-20',
          'answerBy': '2026-12-22T06:30:00Z',
          'currentPhone': null,
          'version': 1,
        },
      ],
    };
    final reports = shopReportsProvider('business-1');
    api.answers['/v1/provider/reports'] = (_) => answerOf('report-1');
    final shown = container.listen(reports, (_, _) {});
    await container.read(reports.future);
    expect(shown.read(), isA<AsyncData<List<ShopReport>>>());

    final held = Completer<Object?>();
    api
      ..userId = 'user-2'
      ..answers['/v1/provider/reports'] = (_) => held.future;
    await container.read(sessionProvider.notifier).signInWithCode('challenge-2', '123456');
    // Today draws an AsyncData alone, so nothing of the first account's is on the screen.
    expect(shown.read(), isNot(isA<AsyncData<List<ShopReport>>>()));

    held.complete(answerOf('report-2'));
    expect([for (final report in await container.read(reports.future)) report.id], ['report-2']);
  });
}
