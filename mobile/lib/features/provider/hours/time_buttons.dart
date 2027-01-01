import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/look/brand_colors.dart';
import '../../../core/look/fitting_row.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'hours_draft.dart';
import 'hours_editor_text.dart';

/// Where a picker opens on a range with no time yet.
const _firstPick = TimeOfDay(hour: 9, minute: 0);

/// Picks a time; the app's is `showTimePicker`, which offers its text-input mode (UX M6).
typedef TimePick = Future<TimeOfDay?> Function(BuildContext context, TimeOfDay initial);

final timePickProvider = Provider<TimePick>(
  (ref) =>
      (context, initial) => showTimePicker(context: context, initialTime: initial),
);

/// "Opens 9:30 AM" and "Closes 9:00 PM", each opening the picker; "Closes Midnight" for a close at
/// 24:00. For a weekly range and for special hours.
class TimeButtons extends ConsumerWidget {
  const TimeButtons({super.key, required this.range, required this.onChanged});

  final TimeRange range;
  final ValueChanged<TimeRange> onChanged;

  static const _sidePadding = 6.0;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final TimeRange(:opensAt, :closesAt) = range;
    FittingItem button(String label, String? time, TimeRange Function(String time) rangeWith) {
      final value = time == null ? '' : ' ${timeTextOf(strings, time)}';
      return (
        words: '$label$value',
        besides: _sidePadding * 2,
        child: OutlinedButton(
          style: OutlinedButton.styleFrom(
            minimumSize: const Size(48, 48),
            padding: const EdgeInsets.symmetric(horizontal: _sidePadding, vertical: 8),
          ),
          onPressed: () async {
            final picked = await _pickTime(context, ref, time);
            if (picked != null) onChanged(rangeWith(picked));
          },
          child: _words(context, label, value),
        ),
      );
    }

    return FittingRow(
      style: Theme.of(context).textTheme.labelLarge,
      items: [
        button(
          strings.mpHoursOpens,
          opensAt,
          (time) => TimeRange(opensAt: time, closesAt: closesAt),
        ),
        button(
          strings.mpHoursCloses,
          closesAt,
          (time) => TimeRange(opensAt: opensAt, closesAt: time),
        ),
      ],
    );
  }

  Widget _words(BuildContext context, String label, String value) => Text.rich(
    TextSpan(
      children: [
        TextSpan(
          text: label,
          style: value.isEmpty ? null : TextStyle(color: BrandColors.of(context).mutedInk),
        ),
        TextSpan(text: value),
      ],
    ),
    textAlign: TextAlign.center,
  );
}

/// Closes [range] at the end of the day, which the picker can't say (UX M6).
class UntilMidnightLink extends StatelessWidget {
  const UntilMidnightLink({super.key, required this.range, required this.onChanged});

  final TimeRange range;
  final ValueChanged<TimeRange> onChanged;

  @override
  Widget build(BuildContext context) => TextButton(
    style: startLinkStyle,
    onPressed: () => onChanged(TimeRange(opensAt: range.opensAt, closesAt: midnightClose)),
    child: Text(AppLocalizations.of(context).mpHoursUntilMidnight),
  );
}

/// A link that starts where the lines over it do.
final startLinkStyle = TextButton.styleFrom(
  minimumSize: const Size(48, 48),
  padding: EdgeInsets.zero,
);

/// A time picked from [current], or from 9:00 when there is none yet, as "HH:mm"; null when the
/// picker is cancelled.
Future<String?> _pickTime(BuildContext context, WidgetRef ref, String? current) async {
  final initial = current == null || current == midnightClose ? _firstPick : _timeOf(current);
  final picked = await ref.read(timePickProvider)(context, initial);
  return picked == null ? null : _textOf(picked);
}

TimeOfDay _timeOf(String time) =>
    TimeOfDay(hour: int.parse(time.substring(0, 2)), minute: int.parse(time.substring(3, 5)));

String _textOf(TimeOfDay time) =>
    '${time.hour.toString().padLeft(2, '0')}:${time.minute.toString().padLeft(2, '0')}';
