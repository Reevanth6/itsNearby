import 'package:material_ui/material_ui.dart';
import 'package:url_launcher/url_launcher.dart';

import '../l10n/generated/app_localizations.dart';

/// Opens [page] in the phone's browser; says so when no browser can open it.
Future<void> openInBrowser(BuildContext context, Uri page) async {
  final messenger = ScaffoldMessenger.of(context);
  final failure = AppLocalizations.of(context).genericError;
  if (!await launchUrl(page, mode: LaunchMode.externalApplication)) {
    messenger.showSnackBar(SnackBar(content: Text(failure)));
  }
}
