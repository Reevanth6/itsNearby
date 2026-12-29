import 'package:material_ui/material_ui.dart';

import '../../../core/look/info_card.dart';
import '../../../core/profile/public_branch.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'hours_text.dart';

/// The week's hours, service and emergency hours of their own, and the coming holidays and special
/// hours (SCR-MC-07, 01 §4.6), each day read as one line ("Monday, 9:00 AM – 6:00 PM").
class ProfileHoursSection extends StatelessWidget {
  const ProfileHoursSection({super.key, required this.hours});

  final ProfileHours hours;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final localeName = strings.localeName;
    final theme = Theme.of(context);
    final rows = decidingRows(hours.regular);
    List<WeeklyHours> othersOf(String scheduleKind) => [
      for (final row in hours.regular)
        if (row.scheduleKind == scheduleKind && !rows.contains(row)) row,
    ];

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
        for (final (title, others) in [
          (strings.hoursService, othersOf(serviceSchedule)),
          (strings.hoursEmergency, othersOf(emergencySchedule)),
        ])
          if (others.isNotEmpty) ...[
            _Heading(title),
            for (final run in dayRunsOf(weekOf(localeName, others, strings.hoursAllDay)))
              FactLine(label: daysText(strings, run), value: run.intervals),
          ],
        if (hours.special.isNotEmpty) ...[
          _Heading(strings.hoursSpecial),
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

class _Heading extends StatelessWidget {
  const _Heading(this.text);

  final String text;

  @override
  Widget build(BuildContext context) =>
      Semantics(header: true, child: Text(text, style: Theme.of(context).textTheme.titleSmall));
}
