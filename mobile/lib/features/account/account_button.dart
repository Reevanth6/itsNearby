import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/error_reporting.dart';
import '../../core/session.dart';
import '../../l10n/generated/app_localizations.dart';
import 'sign_in_screen.dart';

/// App-bar entry to the account until the Account screen exists (SCR-MC-15): "Sign in" for
/// guests, "Sign out" once signed in, and nothing while the stored session is checked, so a
/// returning user never sees "Sign in" flash first.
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
      SignedInSession() => TextButton(
        onPressed: () => _signOut(context, ref),
        child: Text(strings.signOut),
      ),
    };
  }

  /// When the Keystore refuses to delete the session, it stays signed in (so "Sign out" stays and
  /// can be tried again); the user is told it didn't work, and the failure is reported (CS-17).
  Future<void> _signOut(BuildContext context, WidgetRef ref) async {
    final messenger = ScaffoldMessenger.of(context);
    final failure = AppLocalizations.of(context).genericError;
    try {
      await ref.read(sessionProvider.notifier).signOut();
    } on Exception catch (error, stack) {
      reportError(error, stack, 'while signing out');
      messenger.showSnackBar(SnackBar(content: Text(failure)));
    }
  }
}
