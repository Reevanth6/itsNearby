import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';
import 'legal_screen.dart';

/// The app-bar entry to [LegalScreen], in both modes until the Account screen exists (SCR-MC-15).
class LegalButton extends StatelessWidget {
  const LegalButton({super.key});

  @override
  Widget build(BuildContext context) => IconButton(
    icon: const Icon(Icons.policy_outlined),
    tooltip: AppLocalizations.of(context).legal,
    onPressed: () => Navigator.restorablePush(context, LegalScreen.route),
  );
}

/// The same way in words, at the foot of the home (ST-097, UX-54): a shield says too little.
class LegalLink extends StatelessWidget {
  const LegalLink({super.key});

  @override
  Widget build(BuildContext context) => TextButton(
    onPressed: () => Navigator.restorablePush(context, LegalScreen.route),
    child: Text(AppLocalizations.of(context).legalLink, textAlign: TextAlign.center),
  );
}
