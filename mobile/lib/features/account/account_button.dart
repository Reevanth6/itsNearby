import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/app_mode.dart';
import '../../core/browser.dart';
import '../../core/error_reporting.dart';
import '../../core/provider/web_pages.dart';
import '../../core/session.dart';
import '../../l10n/generated/app_localizations.dart';
import '../provider/status/live_status_changes.dart';
import 'sign_in_screen.dart';

/// The account entry in both modes' app bars until the Account screen exists (SCR-MC-15): "Sign
/// in" for guests; once signed in, a menu with the mode switch or "List your business"
/// (ARC-07.7.1, AC-m1.1, AC-m1.2), "Sign out" and "Sign out of all devices" (DEC-060 item 6).
/// Nothing shows while the stored session is checked, so a returning user never sees "Sign in"
/// flash first.
class AccountButton extends ConsumerWidget {
  const AccountButton({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    return switch (ref.watch(sessionProvider)) {
      UnknownSession() => const SizedBox.shrink(),
      // Missing consents: "Sign in" asks for them again (design ST-043 §2.1).
      GuestSession() || ConsentsMissingSession() => TextButton(
        onPressed: () => ensureSignedIn(context, ref),
        child: Text(strings.signIn),
      ),
      SignedInSession() => PopupMenuButton<_AccountAction>(
        icon: const Icon(Icons.account_circle_outlined),
        tooltip: strings.account,
        onSelected: (action) => _act(context, ref, action),
        itemBuilder: (_) => [
          for (final action in _actionsFor(ref))
            PopupMenuItem(value: action, child: Text(_labelOf(action, strings))),
        ],
      ),
    };
  }

  static List<_AccountAction> _actionsFor(WidgetRef ref) {
    final isProviderMode = ref.read(appModeProvider) == AppMode.provider;
    final modeAction = switch ((isProviderMode, ref.read(isProviderModeAvailableProvider))) {
      (true, _) => _AccountAction.customerMode,
      (false, true) => _AccountAction.businessMode,
      (false, false) => _AccountAction.listBusiness,
    };
    return [modeAction, _AccountAction.signOut, _AccountAction.signOutEverywhere];
  }

  static String _labelOf(_AccountAction action, AppLocalizations strings) => switch (action) {
    _AccountAction.businessMode => strings.switchToBusinessMode,
    _AccountAction.customerMode => strings.customerMode,
    _AccountAction.listBusiness => strings.listYourBusiness,
    _AccountAction.signOut => strings.signOut,
    _AccountAction.signOutEverywhere => strings.signOutEverywhere,
  };

  static Future<void> _act(BuildContext context, WidgetRef ref, _AccountAction action) async {
    final modes = ref.read(appModeProvider.notifier);
    switch (action) {
      case _AccountAction.businessMode:
        modes.switchToProvider();
      case _AccountAction.customerMode:
        modes.switchToCustomer();
      case _AccountAction.listBusiness:
        // R0: onboarding is the web's (DEC-060 item 1; the Android wizard is ST-108).
        await openInBrowser(context, ProviderWebPages.onboarding());
      case _AccountAction.signOut:
      case _AccountAction.signOutEverywhere:
        final allDevices = action == _AccountAction.signOutEverywhere;
        // Taken before the confirm opens: this widget may be gone once it closes.
        final session = ref.read(sessionProvider.notifier);
        final messenger = ScaffoldMessenger.of(context);
        final failure = AppLocalizations.of(context).genericError;
        final waitingCount = ref
            .read(liveStatusChangesProvider)
            .values
            .where((changes) => changes.waiting != null)
            .length;
        // UX M5: a change still waiting to be sent is named before it is discarded.
        final mustConfirm = allDevices || waitingCount > 0;
        if (!mustConfirm ||
            await _confirm(context, allDevices: allDevices, waitingCount: waitingCount)) {
          await _signOutWith(session, messenger, failure, allDevices: allDevices);
        }
    }
  }

  /// DEC-060 item 6 and UX M5: a confirm step first; the safe choice comes first and has focus.
  static Future<bool> _confirm(
    BuildContext context, {
    required bool allDevices,
    required int waitingCount,
  }) async {
    final strings = AppLocalizations.of(context);
    final pending = waitingCount > 0 ? strings.mpStatusSignOutPending(waitingCount) : null;
    final isConfirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => AlertDialog(
        title: allDevices ? Text(strings.signOutEverywhereTitle) : null,
        content: Text([if (allDevices) strings.signOutEverywhereBody, ?pending].join('\n\n')),
        actions: [
          TextButton(
            autofocus: true,
            onPressed: () => Navigator.pop(dialogContext, false),
            child: Text(allDevices ? strings.cancel : strings.mpStatusStaySignedIn),
          ),
          TextButton(
            onPressed: () => Navigator.pop(dialogContext, true),
            child: Text(allDevices ? strings.signOutEverywhereConfirm : strings.signOut),
          ),
        ],
      ),
    );
    return isConfirmed ?? false;
  }

  /// When the Keystore refuses to delete the session, it stays signed in (so the menu stays and
  /// sign-out can be tried again); the user is told it didn't work, and the failure is reported
  /// (CS-17). It takes nothing from the widget, which may be gone once the confirm closes.
  static Future<void> _signOutWith(
    SessionNotifier session,
    ScaffoldMessengerState messenger,
    String failure, {
    required bool allDevices,
  }) async {
    try {
      await session.signOut(allDevices: allDevices);
    } on Exception catch (error, stack) {
      reportError(error, stack, 'while signing out');
      messenger.showSnackBar(SnackBar(content: Text(failure)));
    }
  }
}

enum _AccountAction { businessMode, customerMode, listBusiness, signOut, signOutEverywhere }
