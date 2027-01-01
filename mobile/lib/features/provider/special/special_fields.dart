import 'package:material_ui/material_ui.dart';

import '../../../core/look/brand_bar.dart';
import '../../../core/look/info_card.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../hours/day_section.dart';
import '../hours/hours_draft.dart';
import '../hours/hours_editor_text.dart';
import '../hours/time_buttons.dart';
import 'special_checks.dart';
import 'special_text.dart';

// The fields of SCR-MP-04's add form (ST-054 m2b2; ST-097).

/// "From" and "To", each opening the range picker, and their error.
class SpecialDatesField extends StatelessWidget {
  const SpecialDatesField({
    super.key,
    required this.draft,
    required this.problem,
    required this.onPick,
  });

  final SpecialDraft draft;
  final String? problem;
  final VoidCallback onPick;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final fields = [
      DateField(label: strings.mpSpecialFrom, date: draft.dateFrom, onPick: onPick),
      DateField(label: strings.mpSpecialTo, date: draft.dateTo, onPick: onPick),
    ];
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      spacing: 8,
      children: [
        if (hasRoomBeside(context))
          Row(spacing: 10, children: [for (final field in fields) Expanded(child: field)])
        else
          ...fields,
        if (problem case final problem?)
          Semantics(liveRegion: true, child: ProblemText(text: problem)),
      ],
    );
  }
}

/// A date with its name over it; TalkBack reads both: "From: 25 Dec 2026".
class DateField extends StatelessWidget {
  const DateField({super.key, required this.label, required this.date, required this.onPick});

  final String label;
  final String? date;
  final VoidCallback onPick;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final text = Theme.of(context).textTheme;
    final value = switch (date) {
      final date? => dateWithYearOf(strings, date),
      null => strings.mpSpecialPickDate,
    };
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      spacing: 6,
      children: [
        ExcludeSemantics(child: Text(label, style: text.labelLarge)),
        OutlinedButton.icon(
          style: OutlinedButton.styleFrom(
            minimumSize: const Size(48, 52),
            padding: const EdgeInsets.symmetric(horizontal: 12),
            alignment: AlignmentDirectional.centerStart,
            textStyle: text.bodyLarge,
          ),
          onPressed: onPick,
          icon: const Icon(Icons.calendar_today_outlined, size: 20),
          label: Text(value, semanticsLabel: '$label: $value'),
        ),
      ],
    );
  }
}

/// UX SCR-MP-04: the three kinds, as a list (their names are too long to sit side by side).
class SpecialKindField extends StatelessWidget {
  const SpecialKindField({super.key, required this.kind, required this.onChanged});

  final String kind;
  final ValueChanged<String> onChanged;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final text = Theme.of(context).textTheme;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Semantics(header: true, child: Text(strings.mpSpecialKindLabel, style: text.titleMedium)),
        RadioGroup<String>(
          groupValue: kind,
          // A radio only ever chooses its value; none can be cleared.
          onChanged: (chosen) => onChanged(chosen!),
          child: RowsCard(
            margin: const EdgeInsets.only(top: 8),
            rows: [
              for (final kind in specialKinds)
                RadioListTile<String>(
                  value: kind,
                  title: Text(kindTextOf(strings, kind), style: text.labelLarge),
                ),
            ],
          ),
        ),
      ],
    );
  }
}

/// "Opens" and "Closes" as the weekly editor's, with "Open until midnight" for a close at 24:00.
class SpecialTimesField extends StatelessWidget {
  const SpecialTimesField({
    super.key,
    required this.draft,
    required this.problem,
    required this.onChanged,
  });

  final SpecialDraft draft;
  final String? problem;
  final ValueChanged<TimeRange> onChanged;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final range = TimeRange(opensAt: draft.opensAt, closesAt: draft.closesAt);
    return Padding(
      padding: const EdgeInsets.only(top: 12),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          TimeButtons(range: range, onChanged: onChanged),
          if (range.isComplete && isOvernight(range)) Text(rangeTextOf(strings, range)),
          if (problem case final problem?)
            Semantics(liveRegion: true, child: ProblemText(text: problem)),
          if (range.closesAt != midnightClose)
            UntilMidnightLink(range: range, onChanged: onChanged),
        ],
      ),
    );
  }
}
