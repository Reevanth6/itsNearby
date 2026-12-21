import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/session.dart';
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
    await container.read(sessionProvider.notifier).verifyCode('challenge-1', '123456');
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
    await container.read(sessionProvider.notifier).verifyCode('challenge-2', '123456');

    expect(container.read(todaySelectionProvider), (businessId: null, branchId: null));
  });
}
