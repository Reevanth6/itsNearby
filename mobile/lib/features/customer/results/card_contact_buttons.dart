import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/profile/contact_actions.dart';
import '../../../core/profile/contact_links.dart';
import '../../../core/search/search_page.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../profile/contact_runner.dart';

/// 48 dp, as every target on the card (NFR-11, UX review ST-043 §10).
const _targetSize = Size(48, 48);

/// Call and Directions on a first-party card (design ST-043 §4, UX review §10): their own tap
/// targets, which never open the profile.
///
/// A guest's "Sign in to call" and "Sign in for directions" open sign-in and then the dialer or
/// the maps app (ADR-12). A signed-in user's Call dials the card's primary phone; Directions reads
/// the profile's point first, as the card carries none (LOC-05.1). Each tap is counted with the
/// card's group and place in the list (API-21.6, ENG-04).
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
    void runAfterSignIn(ContactAction action) =>
        unawaited(runContactAfterSignIn(context, ref, card.branchId, action, placement));
    final callNumber = contact.callNumber;
    final buttons = [
      if (contact.isSignInRequired)
        TextButton(
          style: TextButton.styleFrom(minimumSize: _targetSize),
          onPressed: () => runAfterSignIn(ContactAction.call),
          child: Text(strings.contactSignInToCall),
        )
      else if (callNumber != null)
        TextButton.icon(
          style: TextButton.styleFrom(minimumSize: _targetSize),
          onPressed: () {
            recordContactClick(ref.read, card.branchId, ContactAction.call, placement);
            unawaited(openExternally(telUri(callNumber)));
          },
          icon: const Icon(Icons.call),
          label: Text(strings.contactCall),
        ),
      if (contact.hasDirections)
        IconButton(
          constraints: BoxConstraints.tight(_targetSize),
          tooltip: contact.isSignInRequired
              ? strings.contactSignInForDirections
              : strings.contactDirections,
          onPressed: () => runAfterSignIn(ContactAction.directions),
          icon: const Icon(Icons.directions),
        ),
    ];
    if (buttons.isEmpty) return const SizedBox.shrink();
    return Padding(
      padding: const EdgeInsetsDirectional.only(start: 4, end: 4, bottom: 4),
      child: Wrap(spacing: 4, runSpacing: 4, children: buttons),
    );
  }
}
