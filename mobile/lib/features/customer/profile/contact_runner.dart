import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/profile/branch_profile.dart';
import '../../../core/profile/contact_actions.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../account/sign_in_screen.dart';

const _snackBarDuration = Duration(seconds: 4);

/// A tap that needs the branch as the API answers a signed-in user: a guest's Call, Directions or
/// Website on the profile, their Call or Directions on a card, and a card's Directions, whose point
/// only the profile carries.
///
/// Sign-in first when needed (ADR-12 return to action), then the branch is read again, now with
/// its contacts and point, and the action opens. Nothing opens when the user left sign-in, left the
/// screen during the read (architect ST-043 §9), or the read failed; a snackbar says why when
/// there was nothing to open (UX review ST-043 §10).
Future<void> runContactAfterSignIn(
  BuildContext context,
  WidgetRef ref,
  String branchId,
  ContactAction action, [
  ContactPlacement? placement,
]) async {
  final isSignedIn = await ensureSignedIn(context, ref);
  if (!isSignedIn || !context.mounted) return;
  final query = (branchId: branchId, languageCode: Localizations.localeOf(context).languageCode);
  final strings = AppLocalizations.of(context);
  final messenger = ScaffoldMessenger.of(context);
  final PublicBranch branch;
  // Kept alive while it is read: a card has no screen watching the profile. Leaving the screen
  // closes this listener with the widget, which cancels the read, so a Back during it ends below
  // and nothing opens (architect ST-043 §9).
  final keepAlive = ref.listenManual(branchProfileProvider(query), (_, _) {});
  try {
    branch = await ref.read(branchProfileProvider(query).future);
  } on Object {
    if (context.mounted) _say(messenger, strings.profileUnavailable);
    return;
  } finally {
    keepAlive.close();
  }
  final outcome = await openContact(ref.read, branch, action, placement);
  switch (outcome) {
    case ContactOutcome.noPhone:
      _say(messenger, strings.profileNoPhone);
    case ContactOutcome.noDirections:
      _say(messenger, strings.profileNoDirections);
    case ContactOutcome.noWebsite:
      _say(messenger, strings.profileNoWebsite);
    case ContactOutcome.opened || ContactOutcome.notOpened:
      break;
  }
}

void _say(ScaffoldMessengerState messenger, String text) =>
    messenger.showSnackBar(SnackBar(content: Text(text), duration: _snackBarDuration));
