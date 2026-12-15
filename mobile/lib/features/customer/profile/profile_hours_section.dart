import 'package:material_ui/material_ui.dart';

import '../../../core/profile/public_branch.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'hours_text.dart';

/// The week's hours and the coming holidays and special hours (SCR-MC-07, 01 §4.6), each day read
/// as one line ("Monday, 9:00 AM – 6:00 PM").
class ProfileHoursSection extends StatelessWidget {
  const ProfileHoursSection({super.key, required this.hours});

  final ProfileHours hours;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final localeName = strings.localeName;
    final theme = Theme.of(context);
    final rows = decidingRows(hours.regular);

    return Padding(
      padding: const EdgeInsets.only(top: 16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Semantics(
            header: true,
            child: Text(strings.hoursTitle, style: theme.textTheme.titleMedium),
          ),
          if (rows.isEmpty)
            Text(strings.hoursNotProvided, style: theme.textTheme.bodySmall)
          else
            for (final day in weekOf(localeName, rows, strings.hoursAllDay))
              _Line(
                label: day.name,
                value: day.intervals.isEmpty ? strings.hoursClosedDay : day.intervals.join(', '),
              ),
          if (hours.special.isNotEmpty) ...[
            const SizedBox(height: 12),
            Semantics(
              header: true,
              child: Text(strings.hoursSpecial, style: theme.textTheme.titleSmall),
            ),
            for (final row in hours.special)
              _Line(
                label: specialDatesText(localeName, row),
                value: [specialText(strings, localeName, row), row.note].nonNulls.join(' · '),
              ),
          ],
        ],
      ),
    );
  }
}

class _Line extends StatelessWidget {
  const _Line({required this.label, required this.value});

  final String label;
  final String value;

  @override
  Widget build(BuildContext context) => MergeSemantics(
    child: Padding(
      padding: const EdgeInsets.symmetric(vertical: 2),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Expanded(flex: 2, child: Text(label)),
          Expanded(flex: 3, child: Text(value)),
        ],
      ),
    ),
  );
}
