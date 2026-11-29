import 'package:flutter_riverpod/flutter_riverpod.dart';

/// One app, two modes (D015, ARC-07.7).
enum AppMode { customer, provider }

/// Whether the signed-in user holds a provider role. Set from `/v1/me` `hasProviderAccess` once
/// OTP sign-in lands (ST-014); false until then.
class ProviderAccessNotifier extends Notifier<bool> {
  @override
  bool build() => false;

  void setHasProviderAccess(bool hasProviderAccess) => state = hasProviderAccess;
}

final hasProviderAccessProvider = NotifierProvider<ProviderAccessNotifier, bool>(
  ProviderAccessNotifier.new,
);

/// Current mode. The app always starts as a customer; provider mode needs a provider role (ARC-07.7).
/// This gate is UX only: the API enforces roles on every provider endpoint (ID-03).
class AppModeNotifier extends Notifier<AppMode> {
  @override
  AppMode build() {
    // Losing the role (sign-out, role removed) drops the user back to customer mode.
    ref.listen(hasProviderAccessProvider, (_, hasProviderAccess) {
      if (!hasProviderAccess) state = AppMode.customer;
    });
    return AppMode.customer;
  }

  /// Ignored without a provider role, so a stray tap or deep link can never open provider screens.
  void switchToProvider() {
    if (ref.read(hasProviderAccessProvider)) state = AppMode.provider;
  }

  void switchToCustomer() => state = AppMode.customer;
}

final appModeProvider = NotifierProvider<AppModeNotifier, AppMode>(AppModeNotifier.new);
