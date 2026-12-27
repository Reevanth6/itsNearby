import 'package:material_ui/material_ui.dart';

import '../../../core/look/info_card.dart';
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

    return InfoCard(
      title: strings.hoursTitle,
      children: [
        if (rows.isEmpty)
          Text(strings.hoursNotProvided, style: theme.textTheme.bodySmall)
        else
          for (final day in weekOf(localeName, rows, strings.hoursAllDay))
            FactLine(
              label: day.name,
              value: day.intervals.isEmpty ? strings.hoursClosedDay : day.intervals.join(', '),
            ),
        if (hours.special.isNotEmpty) ...[
          Semantics(
            header: true,
            child: Text(strings.hoursSpecial, style: theme.textTheme.titleSmall),
          ),
          for (final row in hours.special)
            FactLine(
              label: specialDatesText(localeName, row),
              value: [specialText(strings, localeName, row), row.note].nonNulls.join(' · '),
            ),
        ],
      ],
    );
  }
}
