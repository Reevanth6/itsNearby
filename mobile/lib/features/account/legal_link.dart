import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';
import 'legal_screen.dart';

/// The way to [LegalScreen] at the foot of the home, in words: a shield says too little (ST-097,
/// UX-54). Signed in, the account sheet has it too.
class LegalLink extends StatelessWidget {
  const LegalLink({super.key});

  @override
  Widget build(BuildContext context) => TextButton(
    onPressed: () => Navigator.restorablePush(context, LegalScreen.route),
    child: Text(AppLocalizations.of(context).legalLink, textAlign: TextAlign.center),
  );
}
