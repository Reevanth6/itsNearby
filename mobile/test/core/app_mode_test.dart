import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/app_mode.dart';

void main() {
  late ProviderContainer container;

  setUp(() {
    container = ProviderContainer();
    addTearDown(container.dispose);
  });

  test('app starts in customer mode without provider access (ARC-07.7)', () {
    expect(container.read(appModeProvider), AppMode.customer);
    expect(container.read(hasProviderAccessProvider), isFalse);
  });

  test('provider mode cannot be opened without a provider role', () {
    container.read(appModeProvider.notifier).switchToProvider();

    expect(container.read(appModeProvider), AppMode.customer);
  });

  test('a provider can switch to provider mode and back', () {
    container.read(hasProviderAccessProvider.notifier).update(hasProviderAccess: true);

    container.read(appModeProvider.notifier).switchToProvider();
    expect(container.read(appModeProvider), AppMode.provider);

    container.read(appModeProvider.notifier).switchToCustomer();
    expect(container.read(appModeProvider), AppMode.customer);
  });
}
