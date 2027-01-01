import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/app_mode.dart';
import 'package:itsnearby/core/session.dart';

import '../support/identity_api.dart';
import '../support/test_app.dart';

void main() {
  late FakeIdentityApi api;
  late ProviderContainer container;

  setUp(() {
    api = FakeIdentityApi(DateTime.now);
    container = testContainer(api.adapter);
    addTearDown(container.dispose);
  });

  Future<void> signIn({required bool hasProviderAccess, bool hasProviderOnboarding = false}) async {
    api
      ..hasProviderAccess = hasProviderAccess
      ..hasProviderOnboarding = hasProviderOnboarding;
    await container.read(sessionProvider.notifier).signInWithCode('challenge-1', '123456');
  }

  test('app starts in customer mode without provider access (ARC-07.7)', () {
    expect(container.read(appModeProvider), AppMode.customer);
    expect(container.read(isProviderModeAvailableProvider), isFalse);
  });

  test('provider access comes from the signed-in user (API-10.7 hasProviderAccess)', () async {
    await signIn(hasProviderAccess: true);
    expect(container.read(isProviderModeAvailableProvider), isTrue);

    await signIn(hasProviderAccess: false);
    expect(container.read(isProviderModeAvailableProvider), isFalse);
  });

  test('provider mode cannot be opened without a provider role', () async {
    await signIn(hasProviderAccess: false);

    container.read(appModeProvider.notifier).switchToProvider();

    expect(container.read(appModeProvider), AppMode.customer);
  });

  test('signing out returns the app to customer mode', () async {
    await signIn(hasProviderAccess: true);
    container.read(appModeProvider.notifier).switchToProvider();

    await container.read(sessionProvider.notifier).signOut();

    expect(container.read(appModeProvider), AppMode.customer);
  });

  test('keeping the provider role keeps provider mode', () async {
    await signIn(hasProviderAccess: true);
    container.read(appModeProvider.notifier).switchToProvider();

    await container.read(sessionProvider.notifier).refresh();

    expect(container.read(appModeProvider), AppMode.provider);
  });

  test('a provider can switch to provider mode and back', () async {
    await signIn(hasProviderAccess: true);

    container.read(appModeProvider.notifier).switchToProvider();
    expect(container.read(appModeProvider), AppMode.provider);

    container.read(appModeProvider.notifier).switchToCustomer();
    expect(container.read(appModeProvider), AppMode.customer);
  });

  test('a draft or an open claim alone opens provider mode (AC-m1.2, ARC-07.7.1)', () async {
    await signIn(hasProviderAccess: false, hasProviderOnboarding: true);
    expect(container.read(isProviderModeAvailableProvider), isTrue);

    container.read(appModeProvider.notifier).switchToProvider();

    expect(container.read(appModeProvider), AppMode.provider);
  });

  test('losing the role and the claim on the next refresh drops provider mode (AC-m1.9)', () async {
    await signIn(hasProviderAccess: false, hasProviderOnboarding: true);
    container.read(appModeProvider.notifier).switchToProvider();

    api.hasProviderOnboarding = false;
    await container.read(sessionProvider.notifier).refresh();

    expect(container.read(appModeProvider), AppMode.customer);
  });
}
