import 'package:material_ui/material_ui.dart';

import '../../../core/faults/fault_words.dart';
import '../../../core/offers/public_offer.dart';
import '../../../core/profile/public_branch.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'report_screen.dart';

/// "Report wrong info", quietly at the end of a shop's page, or of one of its items' (ST-071,
/// DEC-093).
class ReportLink extends StatelessWidget {
  const ReportLink({super.key, required this.branch, this.detail});

  final PublicBranch branch;

  /// The item it is about; null for the shop itself.
  final OfferDetail? detail;

  @override
  Widget build(BuildContext context) => Align(
    alignment: AlignmentDirectional.centerStart,
    child: TextButton.icon(
      style: TextButton.styleFrom(padding: EdgeInsets.zero),
      onPressed: () => Navigator.of(context).push(
        MaterialPageRoute<void>(
          settings: const RouteSettings(name: AppScreens.report),
          builder: (_) => ReportScreen(branch: branch, detail: detail),
        ),
      ),
      icon: const Icon(Icons.flag_outlined),
      label: Text(AppLocalizations.of(context).reportLink),
    ),
  );
}
