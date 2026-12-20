import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'session.dart';

/// One app, two modes (D015, ARC-07.7).
enum AppMode { customer, provider }

/// Whether the signed-in user may open provider mode (ARC-07.7.1, DEC-060 item 3): a provider
/// role (MeDto `hasProviderAccess`), or a draft business they created or an open claim
/// (`hasProviderOnboarding`), as of the last sign-in or token refresh. False for guests.
final isProviderModeAvailableProvider = Provider<bool>(
  (ref) => switch (ref.watch(sessionProvider)) {
    SignedInSession(:final user) => user.hasProviderAccess || user.hasProviderOnboarding,
    _ => false,
  },
);

/// Current mode. The app always starts as a customer; provider mode needs
/// [isProviderModeAvailableProvider]. This gate is UX only: the API enforces roles on every
/// provider endpoint (ID-03).
class AppModeNotifier extends Notifier<AppMode> {
  @override
  AppMode build() {
    // Losing it (sign-out, a role removed, a claim closed) drops the user back to customer mode
    // (AC-m1.9).
    ref.listen(isProviderModeAvailableProvider, (_, isAvailable) {
      if (!isAvailable) state = AppMode.customer;
    });
    return AppMode.customer;
  }

  /// Ignored when provider mode isn't available, so a stray tap can never open provider screens.
  void switchToProvider() {
    if (ref.read(isProviderModeAvailableProvider)) state = AppMode.provider;
  }

  void switchToCustomer() => state = AppMode.customer;
}

final appModeProvider = NotifierProvider<AppModeNotifier, AppMode>(AppModeNotifier.new);
