import 'package:material_ui/material_ui.dart';

import '../../../core/profile/public_branch.dart';
import '../../../l10n/generated/app_localizations.dart';

/// DEC-073 item 3: nothing it sells is shown any more.
bool isClosedForGood(PublicBranch branch) =>
    branch.operationalStatus == OperationalStatus.permanentlyClosed;

/// What a closed business says first, in words, never by colour alone (DEC-034), and that nobody
/// manages an unmanaged one (V2-LIF-03.1). Nothing for any other.
class ProfileBanners extends StatelessWidget {
  const ProfileBanners({super.key, required this.branch});

  final PublicBranch branch;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        ...switch (branch.operationalStatus) {
          OperationalStatus.operational => const [],
          OperationalStatus.temporarilyClosed => [
            _Notice(text: strings.profileTemporarilyClosed, isStrong: true),
          ],
          OperationalStatus.permanentlyClosed => [
            _Notice(
              text: strings.profilePermanentlyClosed,
              body: strings.profilePermanentlyClosedBody,
              isStrong: true,
            ),
          ],
        },
        if (branch.isUnmanaged) _Notice(text: strings.profileUnmanagedNotice(strings.appName)),
      ],
    );
  }
}

class _Notice extends StatelessWidget {
  const _Notice({required this.text, this.body, this.isStrong = false});

  final String text;
  final String? body;
  final bool isStrong;

  @override
  Widget build(BuildContext context) => Card(
    margin: const EdgeInsets.only(top: 12),
    color: Theme.of(context).colorScheme.surfaceContainerHighest,
    child: Padding(
      padding: const EdgeInsets.all(12),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(text, style: isStrong ? const TextStyle(fontWeight: FontWeight.bold) : null),
          if (body case final body?) Text(body),
        ],
      ),
    ),
  );
}
