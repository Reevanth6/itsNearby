import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/look/brand_colors.dart';
import '../../../core/profile/contact_actions.dart';
import '../../../core/profile/contact_links.dart';
import '../../../core/profile/public_branch.dart';
import '../../../core/profile/shop_title.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'contact_layout.dart';
import 'contact_runner.dart';

/// The profile's contact buttons (SCR-MC-07, design ST-043 §4), or null when it has none: a
/// permanently closed business (DEC-034), or a signed-in answer with no well-formed phone, point or
/// website.
///
/// A guest sees "Sign in to call" where there is a number (BUG-035) and, unless the business serves
/// an area, Directions, which asks to sign in first (ADR-12, LOC-05.1); a signed-in user sees Call
/// with the grouped number, WhatsApp and Directions where the branch has them. Last, on the
/// business's own page alone ([isWebsiteShown]), the website that staff approved (ST-121 design
/// §8).
Widget? contactBarOf(
  BuildContext context,
  WidgetRef ref,
  PublicBranch branch, {
  bool isWebsiteShown = false,
}) {
  if (branch.operationalStatus == OperationalStatus.permanentlyClosed) return null;
  final strings = AppLocalizations.of(context);
  final buttons = [
    ...branch.isContactAvailable
        ? _signedInButtons(context, ref, strings, branch)
        : _guestButtons(context, ref, strings, branch),
    if (isWebsiteShown) ?_websiteButton(context, ref, strings, branch),
  ];
  if (buttons.isEmpty) return null;
  final name = shopTitleOf(branch, strings.localeName).full;
  final colors = BrandColors.of(context);
  return Material(
    color: colors.card,
    shape: Border(top: BorderSide(color: colors.hairline)),
    child: SafeArea(
      top: false,
      child: Semantics(
        container: true,
        label: strings.contactBarLabel(name),
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [ContactLayout(buttons: buttons)],
          ),
        ),
      ),
    ),
  );
}

ContactTarget _targetOf(PublicBranch branch, AppLocalizations strings) =>
    (branchId: branch.id, name: shopTitleOf(branch, strings.localeName).title);

List<Widget> _guestButtons(
  BuildContext context,
  WidgetRef ref,
  AppLocalizations strings,
  PublicBranch branch,
) {
  void run(ContactAction action) =>
      unawaited(runContactAfterSignIn(context, ref, _targetOf(branch, strings), action));
  final style = contactButtonStyle(context);
  return [
    if (branch.hasPhone)
      FilledButton.icon(
        style: style,
        onPressed: () => run(ContactAction.call),
        icon: const Icon(Icons.call),
        label: Text(strings.contactSignInToCall),
      ),
    // A service area never offers Directions, even behind sign-in (LOC-05.1).
    if (branch.locationType != LocationType.serviceAreaOnly)
      OutlinedButton.icon(
        style: style,
        onPressed: () => run(ContactAction.directions),
        icon: const Icon(Icons.directions),
        label: Text(strings.contactDirections, semanticsLabel: strings.contactSignInForDirections),
      ),
  ];
}

/// The website: a guest signs in first, as for a call; a signed-in user's opens in their browser.
Widget? _websiteButton(
  BuildContext context,
  WidgetRef ref,
  AppLocalizations strings,
  PublicBranch branch,
) {
  final isGuest = !branch.isContactAvailable;
  if (isGuest ? !branch.hasWebsite : branch.website == null) return null;
  const action = ContactAction.website;
  return OutlinedButton.icon(
    style: contactButtonStyle(context),
    onPressed: () => unawaited(
      isGuest
          ? runContactAfterSignIn(context, ref, _targetOf(branch, strings), action)
          : openContact(ref.read, branch, action),
    ),
    icon: const Icon(Icons.language),
    label: Text(
      strings.contactWebsite,
      semanticsLabel: isGuest ? strings.contactSignInForWebsite : null,
    ),
  );
}

List<Widget> _signedInButtons(
  BuildContext context,
  WidgetRef ref,
  AppLocalizations strings,
  PublicBranch branch,
) {
  final style = contactButtonStyle(context);
  void open(ContactAction action) => unawaited(openContact(ref.read, branch, action));
  final callNumber = callNumberOf(branch);
  return [
    if (callNumber != null)
      FilledButton.icon(
        style: style,
        onPressed: () => open(ContactAction.call),
        icon: const Icon(Icons.call),
        // Shown grouped and read out in its groups, never as one large number (UX review §10).
        label: Text(
          '${strings.contactCall} ${groupedNumber(callNumber)}',
          semanticsLabel:
              '${strings.contactCall}, ${strings.contactPhoneLabel(spokenNumber(callNumber))}',
        ),
      ),
    if (whatsAppNumberOf(branch) != null)
      OutlinedButton.icon(
        style: style,
        onPressed: () => open(ContactAction.whatsApp),
        icon: const Icon(Icons.chat),
        label: Text(strings.contactWhatsApp),
      ),
    if (directionsPointOf(branch) != null)
      OutlinedButton.icon(
        style: style,
        onPressed: () => open(ContactAction.directions),
        icon: const Icon(Icons.directions),
        label: Text(strings.contactDirections),
      ),
  ];
}
