import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/api_reach.dart';
import '../../../core/look/hint_lines.dart';
import '../../../core/provider/provider_api.dart';
import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../customer/profile/hours_text.dart';
import '../hours/day_card.dart';
import '../hours/hours_draft.dart';
import '../hours/hours_editor_text.dart';
import '../status/status_panels.dart';
import '../today/today_providers.dart';
import 'special_checks.dart';
import 'special_text.dart';

/// Picks a first and a last day between [first] and [last]; the app's is `showDateRangePicker`.
typedef DateRangePick = Future<DateTimeRange?> Function(
  BuildContext context, {
  required DateTime first,
  required DateTime last,
  DateTimeRange? initial,
});

final dateRangePickProvider = Provider<DateRangePick>(
  (ref) =>
      (context, {required first, required last, initial}) => showDateRangePicker(
        context: context,
        firstDate: first,
        lastDate: last,
        initialDateRange: initial,
      ),
);

/// The key of the last add sent, with the body it was sent with (security ST-053 S-68).
typedef _SentAdd = ({SpecialHoursEntry entry, String idempotencyKey});

/// SCR-MP-04's add form (ST-054 m2b2; UX SCR-MP-04 Special days; PO AC-m2.7, AC-m2.10): the
/// dates, the kind, its times, a note. Pops with true once the row is added. Nothing is queued
/// offline: Add waits for a connection, and the form stays as filled.
class SpecialFormScreen extends ConsumerStatefulWidget {
  const SpecialFormScreen({super.key, required this.branch, required this.rows});

  final BranchSummary branch;

  /// The branch's rows as the list shows them, for the overlap check.
  final List<SpecialHoursEntry> rows;

  @override
  ConsumerState<SpecialFormScreen> createState() => _SpecialFormScreenState();
}

class _SpecialFormScreenState extends ConsumerState<SpecialFormScreen> {
  late var _rows = widget.rows;
  var _draft = const SpecialDraft();
  var _isSending = false;

  /// An Add was tried: problems are shown from then on, as the user fixes them.
  var _hasTried = false;
  Map<SpecialField, SpecialProblem> _refusals = const {};
  _SentAdd? _lastSent;

  /// A refusal that isn't of one field (UX N6: in the screen, announced).
  String _result = '';

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final problems = _hasTried
        ? {...problemsOfDraft(_draft, _rows), ..._refusals}
        : const <SpecialField, SpecialProblem>{};
    String? problemOf(SpecialField field) => switch (problems[field]) {
      final SpecialProblem problem => problemTextOfSpecial(strings, problem),
      null => null,
    };
    return Scaffold(
      appBar: AppBar(title: Text(strings.mpSpecialAdd)),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          const OfflineBanner(),
          _DatesField(draft: _draft, problem: problemOf(SpecialField.dates), onPick: _pickDates),
          const SizedBox(height: 16),
          _KindField(
            kind: _draft.kind,
            onChanged: (kind) => _edit(_draft.copyWith(kind: kind)),
          ),
          if (_draft.hasTimes)
            _TimesField(
              draft: _draft,
              problem: problemOf(SpecialField.times),
              onChanged: (opensAt, closesAt) => _edit(_draft.withTimes(opensAt, closesAt)),
            ),
          const SizedBox(height: 16),
          TextField(
            maxLength: maxNoteLength,
            decoration: InputDecoration(
              labelText: strings.mpSpecialNote,
              helperText: strings.mpSpecialNoteHint,
              helperMaxLines: hintMaxLines,
              errorText: problemOf(SpecialField.note),
              errorMaxLines: 3,
            ),
            onChanged: (note) => _edit(_draft.copyWith(note: note)),
          ),
        ],
      ),
      bottomNavigationBar: _submitBar(strings),
    );
  }

  Widget _submitBar(AppLocalizations strings) {
    final isOffline = ref.watch(apiReachProvider.select((reach) => reach.isOffline));
    return SafeArea(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Semantics(container: true, liveRegion: true, child: Text(_result)),
            FilledButton(
              style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48)),
              onPressed: isOffline || _isSending ? null : _submit,
              child: Text(strings.mpSpecialSubmit),
            ),
            if (isOffline) Text(strings.mpCommonNeedsConnection),
          ],
        ),
      ),
    );
  }

  void _edit(SpecialDraft draft) => setState(() {
    _draft = draft;
    // A refusal was of what was sent: an edit may have fixed it, and the checks run again on Add.
    _refusals = const {};
    _result = '';
  });

  Future<void> _pickDates() async {
    final today = pickerDateOf(indiaDateOf(ref.read(serverClockProvider)()));
    final (dateFrom, dateTo) = (_draft.dateFrom, _draft.dateTo);
    final picked = await ref.read(dateRangePickProvider)(
      context,
      first: today,
      last: DateTime(today.year, today.month, today.day + maxDaysAhead),
      initial: dateFrom == null || dateTo == null
          ? null
          : DateTimeRange(start: pickerDateOf(dateFrom), end: pickerDateOf(dateTo)),
    );
    if (picked == null || !mounted) return;
    _edit(_draft.copyWith(dateFrom: dateKeyOf(picked.start), dateTo: dateKeyOf(picked.end)));
  }

  Future<void> _submit() async {
    setState(() {
      _hasTried = true;
      _refusals = const {};
      _result = '';
    });
    final draft = _draft;
    if (problemsOfDraft(draft, _rows).isNotEmpty) return;
    final api = ref.read(providerApiProvider);
    final entry = draft.toEntry();
    final sent = switch (_lastSent) {
      final _SentAdd last when last.entry == entry => last,
      _ => (entry: entry, idempotencyKey: api.newIdempotencyKey()),
    };
    _lastSent = sent;
    setState(() => _isSending = true);
    try {
      await api.addSpecialHours(widget.branch.id, entry, idempotencyKey: sent.idempotencyKey);
      if (mounted) Navigator.pop(context, true);
    } on ApiProblem catch (problem) {
      if (!mayStillBeAdded(problem)) _lastSent = null;
      if (mounted) await _onRefused(draft, problem);
    } finally {
      if (mounted) setState(() => _isSending = false);
    }
  }

  /// [sent] is the form as Add sent it: an edit made while the add was on its way doesn't move
  /// the refusal. A field that the form no longer shows (times, after a switch to Closed) has its
  /// refusal said under Add, so it is seen.
  Future<void> _onRefused(SpecialDraft sent, ApiProblem problem) async {
    if (isOverlap(problem)) return _reReadAfterOverlap(sent.toEntry());
    if (refusalOf(problem, sent) case (final field, final refusal) when _isShown(field)) {
      return setState(() => _refusals = {field: refusal});
    }
    setState(() => _result = failureTextOf(AppLocalizations.of(context), problem));
  }

  bool _isShown(SpecialField field) => field != SpecialField.times || _draft.hasTimes;

  /// A row the list didn't show yet (added elsewhere): read the rows again to name it.
  Future<void> _reReadAfterOverlap(SpecialHoursEntry entry) async {
    // The list reads again too, whichever way this ends.
    ref.invalidate(branchScheduleProvider(widget.branch.id));
    List<SpecialHoursEntry>? latestRows;
    try {
      final latest = await ref.read(providerApiProvider).branchSchedule(widget.branch.id);
      latestRows = [for (final row in latest.specialHours) row.entry];
    } on ApiProblem {
      // The rows as they were: the overlap is then named without its dates.
    }
    if (!mounted) return;
    setState(() {
      _rows = latestRows ?? _rows;
      _refusals = {
        SpecialField.dates: OverlapsEntry(overlapOf(entry.dateFrom, entry.dateTo, _rows)),
      };
    });
  }
}

/// "From" and "To", each opening the range picker; TalkBack reads the dates and their error.
class _DatesField extends StatelessWidget {
  const _DatesField({required this.draft, required this.problem, required this.onPick});

  final SpecialDraft draft;
  final String? problem;
  final VoidCallback onPick;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    String textOf(String? date) => date == null ? '' : dateText(strings.localeName, date);
    final problem = this.problem;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Wrap(
          spacing: 8,
          children: [
            LabelledValueButton(
              label: strings.mpSpecialFrom,
              value: textOf(draft.dateFrom),
              onPressed: onPick,
            ),
            LabelledValueButton(
              label: strings.mpSpecialTo,
              value: textOf(draft.dateTo),
              onPressed: onPick,
            ),
          ],
        ),
        if (problem != null) Semantics(liveRegion: true, child: ProblemText(text: problem)),
      ],
    );
  }
}

/// UX SCR-MP-04: the three kinds, as a list (their names are too long to sit side by side).
class _KindField extends StatelessWidget {
  const _KindField({required this.kind, required this.onChanged});

  final String kind;
  final ValueChanged<String> onChanged;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(strings.mpSpecialKindLabel, style: Theme.of(context).textTheme.titleSmall),
        RadioGroup<String>(
          groupValue: kind,
          onChanged: (chosen) => onChanged(chosen!),
          child: Column(
            children: [
              for (final kind in specialKinds)
                RadioListTile<String>(
                  value: kind,
                  title: Text(kindTextOf(strings, kind)),
                  secondary: Icon(kindIconOf(kind)),
                ),
            ],
          ),
        ),
      ],
    );
  }
}

/// "Opens" and "Closes" as the weekly editor's, with "Midnight" for a close at 24:00.
class _TimesField extends ConsumerWidget {
  const _TimesField({required this.draft, required this.problem, required this.onChanged});

  final SpecialDraft draft;
  final String? problem;
  final void Function(String? opensAt, String? closesAt) onChanged;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final (opensAt, closesAt) = (draft.opensAt, draft.closesAt);
    final problem = this.problem;
    Future<void> pick(String? current, void Function(String time) apply) async {
      final picked = await pickTimeText(context, ref, current);
      if (picked != null) apply(picked);
    }

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Wrap(
          spacing: 8,
          crossAxisAlignment: WrapCrossAlignment.center,
          children: [
            LabelledValueButton(
              label: strings.mpHoursOpens,
              value: opensAt == null ? '' : timeTextOf(strings, opensAt),
              onPressed: () => pick(opensAt, (time) => onChanged(time, closesAt)),
            ),
            LabelledValueButton(
              label: strings.mpHoursCloses,
              value: closesAt == null ? '' : timeTextOf(strings, closesAt),
              onPressed: () => pick(closesAt, (time) => onChanged(opensAt, time)),
            ),
            FilterChip(
              label: Text(strings.mpHoursMidnight),
              selected: closesAt == midnightClose,
              onSelected: (isMidnight) => onChanged(opensAt, isMidnight ? midnightClose : null),
            ),
          ],
        ),
        if (opensAt != null && closesAt != null && opensAt != closesAt)
          Text(rangeTextOf(strings, TimeRange(opensAt: opensAt, closesAt: closesAt))),
        if (problem != null) Semantics(liveRegion: true, child: ProblemText(text: problem)),
      ],
    );
  }
}
