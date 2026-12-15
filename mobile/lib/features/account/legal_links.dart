import 'package:material_ui/material_ui.dart';

import '../../core/api_client.dart';
import '../../core/browser.dart';
import '../../l10n/generated/app_localizations.dart';

/// LEG-04: the current Terms and Privacy Notice, opened in the browser so the screen keeps what
/// was typed. The pages come with ST-080.
class LegalLinks extends StatelessWidget {
  const LegalLinks({super.key});

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Wrap(
      children: [
        TextButton(onPressed: () => _open(context, 'terms'), child: Text(strings.termsOfUse)),
        TextButton(onPressed: () => _open(context, 'privacy'), child: Text(strings.privacyNotice)),
      ],
    );
  }

  Future<void> _open(BuildContext context, String slug) {
    final languageCode = Localizations.localeOf(context).languageCode;
    return openInBrowser(context, Uri.parse('$webBaseUrl/$languageCode/legal/$slug'));
  }
}
