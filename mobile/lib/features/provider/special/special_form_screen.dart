import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/api_reach.dart';
import '../../../core/look/brand_bar.dart';
import '../../../core/look/labelled_field.dart';
import '../../../core/provider/provider_api.dart';
import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../common/action_foot_bar.dart';
import '../status/status_panels.dart';
import '../today/today_providers.dart';
import 'special_checks.dart';
import 'special_fields.dart';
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
      appBar: AppBar(title: BarTitle(strings.mpSpecialAdd)),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          const OfflineBanner(),
          SpecialDatesField(
            draft: _draft,
            problem: problemOf(SpecialField.dates),
            onPick: _pickDates,
          ),
          const SizedBox(height: 16),
          SpecialKindField(
            kind: _draft.kind,
            onChanged: (kind) => _edit(_draft.copyWith(kind: kind)),
          ),
          if (_draft.hasTimes)
            SpecialTimesField(
              draft: _draft,
              problem: problemOf(SpecialField.times),
              onChanged: (range) => _edit(_draft.withTimes(range.opensAt, range.closesAt)),
            ),
          const SizedBox(height: 16),
          LabelledField(
            label: strings.mpSpecialNote,
            child: TextField(
              maxLength: maxNoteLength,
              decoration: InputDecoration(
                helperText: strings.mpSpecialNoteHint,
                errorText: problemOf(SpecialField.note),
                errorMaxLines: 3,
              ),
              onChanged: (note) => _edit(_draft.copyWith(note: note)),
            ),
          ),
        ],
      ),
      bottomNavigationBar: _submitBar(strings),
    );
  }

  Widget _submitBar(AppLocalizations strings) {
    final isOffline = ref.watch(apiReachProvider.select((reach) => reach.isOffline));
    return ActionFootBar(
      label: strings.mpSpecialSubmit,
      result: _result,
      isOffline: isOffline,
      onPressed: isOffline || _isSending ? null : _submit,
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
