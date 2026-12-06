import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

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
      GuestSession() => TextButton(
        onPressed: () => ensureSignedIn(context, ref),
        child: Text(strings.signIn),
      ),
      SignedInSession() => TextButton(
        onPressed: ref.read(sessionProvider.notifier).signOut,
        child: Text(strings.signOut),
      ),
    };
  }
}
