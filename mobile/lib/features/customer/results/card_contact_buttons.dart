import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/profile/contact_actions.dart';
import '../../../core/search/search_page.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../profile/contact_layout.dart';
import 'card_contact_runner.dart';

/// Call and Directions on a first-party card (design ST-043 §4, UX review §10): their own tap
/// targets, which never open the profile.
///
/// A guest's "Sign in to call", offered where there is a number (BUG-035), and Directions open
/// sign-in and then the dialer or the maps app (ADR-12). A signed-in user's Call dials the card's
/// primary phone; Directions reads the profile's point first, as the card carries none (LOC-05.1).
/// Each tap is counted with the card's group and place in the list (API-21.6, ENG-04).
class CardContactButtons extends ConsumerWidget {
  const CardContactButtons({
    super.key,
    required this.card,
    required this.contact,
    required this.rankPosition,
  });

  final ResultCard card;
  final CardContact contact;

  /// 1-based, in the list as shown.
  final int rankPosition;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final placement = (resultKind: card.kind, rankPosition: rankPosition);
    final target = (branchId: card.branchId, name: card.shopName ?? card.title);
    void runAfterSignIn(ContactAction action) =>
        CardContactRunner.of(context).run(target, action, placement);
    final callNumber = contact.callNumber;
    final style = contactButtonStyle(context);
    final callAsGuest = contact.isSignInRequired && contact.hasPhone;
    final buttons = [
      if (callAsGuest)
        FilledButton.icon(
          style: style,
          onPressed: () => runAfterSignIn(ContactAction.call),
          icon: const Icon(Icons.call),
          label: Text(strings.contactSignInToCall),
        )
      else if (callNumber != null)
        FilledButton.icon(
          style: style,
          onPressed: () => unawaited(openCardCall(ref.read, card.branchId, callNumber, placement)),
          icon: const Icon(Icons.call),
          label: Text(strings.contactCall),
        ),
      if (contact.hasDirections)
        OutlinedButton.icon(
          style: style,
          onPressed: () => runAfterSignIn(ContactAction.directions),
          icon: const Icon(Icons.directions),
          label: Text(
            strings.contactDirections,
            semanticsLabel: contact.isSignInRequired ? strings.contactSignInForDirections : null,
          ),
        ),
    ];
    if (buttons.isEmpty) return const SizedBox.shrink();
    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
      child: ContactLayout(buttons: buttons),
    );
  }
}
