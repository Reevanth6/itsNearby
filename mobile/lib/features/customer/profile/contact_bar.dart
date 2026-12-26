import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/look/brand_colors.dart';
import '../../../core/profile/contact_actions.dart';
import '../../../core/profile/contact_links.dart';
import '../../../core/profile/public_branch.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'contact_runner.dart';
import 'profile_view.dart';

/// 48 dp high at least, however short the label (NFR-11, UX review ST-043 §10).
final _buttonSize = ButtonStyle(minimumSize: WidgetStateProperty.all(const Size(48, 48)));

/// The profile's contact buttons (SCR-MC-07, design ST-043 §4), or null when it has none: a
/// permanently closed business (DEC-034), or a signed-in answer with no well-formed phone or point.
///
/// A guest sees "Sign in to call" and, unless the business serves an area, "Sign in for
/// directions" (ADR-12, LOC-05.1); a signed-in user sees Call with the grouped number, WhatsApp and
/// Directions where the branch has them. The buttons wrap rather than clip at 200 % text in
/// Kannada (UX review ST-043 §10).
Widget? contactBarOf(BuildContext context, WidgetRef ref, PublicBranch branch) {
  if (branch.operationalStatus == OperationalStatus.permanentlyClosed) return null;
  final strings = AppLocalizations.of(context);
  final buttons = branch.isContactAvailable
      ? _signedInButtons(ref, strings, branch)
      : _guestButtons(context, ref, strings, branch);
  if (buttons.isEmpty) return null;
  final name = namesOf(branch, strings.localeName).name;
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
          padding: const EdgeInsets.all(8),
          child: Wrap(spacing: 8, runSpacing: 8, children: buttons),
        ),
      ),
    ),
  );
}

List<Widget> _guestButtons(
  BuildContext context,
  WidgetRef ref,
  AppLocalizations strings,
  PublicBranch branch,
) {
  void run(ContactAction action) =>
      unawaited(runContactAfterSignIn(context, ref, branch.id, action));
  return [
    FilledButton.icon(
      style: _buttonSize,
      onPressed: () => run(ContactAction.call),
      icon: const Icon(Icons.call),
      label: Text(strings.contactSignInToCall),
    ),
    // A service area never offers Directions, even behind sign-in (LOC-05.1).
    if (branch.locationType != LocationType.serviceAreaOnly)
      OutlinedButton.icon(
        style: _buttonSize,
        onPressed: () => run(ContactAction.directions),
        icon: const Icon(Icons.directions),
        label: Text(strings.contactSignInForDirections),
      ),
  ];
}

List<Widget> _signedInButtons(WidgetRef ref, AppLocalizations strings, PublicBranch branch) {
  void open(ContactAction action) => unawaited(openContact(ref.read, branch, action));
  final callNumber = callNumberOf(branch);
  return [
    if (callNumber != null)
      FilledButton.icon(
        style: _buttonSize,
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
        style: _buttonSize,
        onPressed: () => open(ContactAction.whatsApp),
        icon: const Icon(Icons.chat),
        label: Text(strings.contactWhatsApp),
      ),
    if (directionsPointOf(branch) != null)
      OutlinedButton.icon(
        style: _buttonSize,
        onPressed: () => open(ContactAction.directions),
        icon: const Icon(Icons.directions),
        label: Text(strings.contactDirections),
      ),
  ];
}
