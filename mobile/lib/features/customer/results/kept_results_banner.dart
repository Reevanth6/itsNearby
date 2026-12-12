import 'package:material_ui/material_ui.dart';

import '../../../core/notice_text.dart';
import '../../../l10n/generated/app_localizations.dart';

/// Over a search's first page kept from earlier, shown with no connection (SCR-MC-05, OD-13):
/// "You're offline. Showing results from 3:05 PM.", read out as it appears, with Try again. A kept
/// page is at most 24 hours old, so it is from today or yesterday.
class KeptResultsBanner extends StatelessWidget {
  const KeptResultsBanner({
    super.key,
    required this.keptAt,
    required this.now,
    required this.onRetry,
  });

  final DateTime keptAt;
  final DateTime now;
  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    // Stored in UTC: shown in the phone's time.
    final kept = keptAt.toLocal();
    final today = now.toLocal();
    final isToday = kept.year == today.year && kept.month == today.month && kept.day == today.day;
    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 8, 16, 0),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          NoticeText(isToday ? strings.resultsKept(kept) : strings.resultsKeptYesterday(kept)),
          const SizedBox(height: 8),
          FilledButton(onPressed: onRetry, child: Text(strings.tryAgain)),
        ],
      ),
    );
  }
}
