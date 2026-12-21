import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/api_reach.dart';
import '../../../core/provider/provider_api.dart';
import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../status/status_panels.dart';
import '../today/today_providers.dart';
import '../today/today_text.dart';
import 'hours_checks.dart';
import 'hours_draft.dart';
import 'hours_editor_text.dart';
import 'hours_sections.dart';

const _badRequestStatus = 400;
const _preconditionFailedStatus = 412;
const _tooManyRequestsStatus = 429;

/// UX N6: Undo stays 10 s, longer than a SnackBar's default.
const undoDuration = Duration(seconds: 10);

/// SCR-MP-04's weekly hours (ST-054 m2b; UX SCR-MP-04 Hours, M6, Q6; PO AC-m2.4 to AC-m2.6 and
/// AC-m2.10) for the branch Today chose. Every kind the branch has is a section; one Save sends
/// them all, over the version read (API-40.10 replaces every kind, so one it didn't touch goes
/// back as read). Nothing is queued offline: Save waits for a connection, and the edits stay.
class HoursScreen extends ConsumerStatefulWidget {
  const HoursScreen({super.key, required this.branch});

  final BranchSummary branch;

  @override
  ConsumerState<HoursScreen> createState() => _HoursScreenState();
}

class _HoursScreenState extends ConsumerState<HoursScreen> {
  final _scroll = ScrollController();
  final _summaryFocus = FocusNode();
  final _rangeKeys = <RangeKey, GlobalKey>{};

  /// The hours as last read or saved, and the version they are at.
  HoursDraft? _saved;
  int? _version;
  HoursDraft? _draft;
  var _isSaving = false;

  /// A Save was tried: problems are shown from then on, as the user fixes them.
  var _hasTriedSave = false;
  Map<RangeKey, RangeProblem> _refusals = const {};
  var _isChangedElsewhere = false;

  /// Where a copy's Undo was shown; it goes with the screen. The screen shows no other SnackBar
  /// (its results are in the status line, UX N6), and a new copy replaces the last Undo, so the
  /// messenger's current SnackBar is this screen's Undo whenever there is one.
  ScaffoldMessengerState? _undoMessenger;

  /// The last save's line (UX N6: in the screen, announced, not only a SnackBar).
  String _result = '';

  @override
  void dispose() {
    _scroll.dispose();
    _summaryFocus.dispose();
    super.dispose();
  }

  bool get _isEdited => _draft != _saved;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final languageCode = Localizations.localeOf(context).languageCode;
    final schedule = ref.watch(branchScheduleProvider(widget.branch.id));
    if (schedule case AsyncData(:final value) when _draft == null) _adopt(value);
    final branchName = schedule.value?.nameIn(languageCode) ?? widget.branch.nameIn(languageCode);
    return PopScope(
      canPop: !_isEdited,
      onPopInvokedWithResult: (didPop, _) => didPop ? _onLeft() : _askToLeave(),
      child: Scaffold(
        appBar: AppBar(title: Text(branchName)),
        body: switch (_draft) {
          final HoursDraft draft => _editor(draft),
          null when schedule.hasError => _LoadFailed(
            problem: schedule.error,
            onRetry: () => ref.invalidate(branchScheduleProvider(widget.branch.id)),
          ),
          null => const Center(child: CircularProgressIndicator()),
        },
        bottomNavigationBar: _draft == null ? null : _saveBar(strings),
      ),
    );
  }

  void _adopt(BranchSchedule schedule) {
    _saved = HoursDraft.of(schedule.regularHours);
    _draft = _saved;
    _version = schedule.version;
  }

  Widget _editor(HoursDraft draft) {
    final problems = _shownProblems(draft);
    return SingleChildScrollView(
      controller: _scroll,
      padding: const EdgeInsets.all(16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          const OfflineBanner(),
          if (_isChangedElsewhere) ConflictBanner(onReload: _reloadLatest),
          if (problems.isNotEmpty)
            HoursErrorSummary(focusNode: _summaryFocus, problems: problems, onOpen: _scrollTo),
          for (final kind in draft.kinds.keys)
            KindSection(
              kind: kind,
              days: draft.daysOf(kind),
              problems: problems,
              keyOf: _keyOf,
              onDayChanged: (dayOfWeek, day) => _edit(draft.withDay(kind, dayOfWeek, day)),
              onCopy: (target) => _copy(kind, target),
            ),
          EmergencySwitch(
            hasEmergency: draft.kinds.containsKey(emergencyKind),
            onChanged: (isOn) =>
                _edit(isOn ? draft.withKind(emergencyKind) : draft.withoutKind(emergencyKind)),
          ),
        ],
      ),
    );
  }

  Widget _saveBar(AppLocalizations strings) {
    final isOffline = ref.watch(apiReachProvider.select((reach) => reach.isOffline));
    return SaveBar(
      result: _result,
      isOffline: isOffline,
      onSave: isOffline || _isSaving || !_isEdited ? null : _save,
    );
  }

  Map<RangeKey, RangeProblem> _shownProblems(HoursDraft draft) =>
      _hasTriedSave ? {...problemsOf(draft), ..._refusals} : const {};

  GlobalKey _keyOf(RangeKey key) => _rangeKeys.putIfAbsent(key, GlobalKey.new);

  void _edit(HoursDraft draft) => setState(() {
    _draft = draft;
    // A refusal was of what was sent: an edit may have fixed it, and the checks run again on Save.
    _refusals = const {};
    _result = '';
  });

  /// UX SCR-MP-04 copying: "Copied to {days}" with Undo, which puts back the kind as it was.
  void _copy(String kind, CopyTarget target) {
    final before = _draft!;
    _edit(before.withMondayCopiedTo(kind, target));
    final strings = AppLocalizations.of(context);
    _undoMessenger = ScaffoldMessenger.of(context)..removeCurrentSnackBar();
    _undoMessenger!.showSnackBar(
      SnackBar(
        content: Text(strings.mpHoursCopied(copiedDaysOf(strings, target))),
        duration: undoDuration,
        action: SnackBarAction(
          label: strings.mpCommonUndo,
          // A route can be removed without a pop (another screen replacing it), which leaves
          // the Undo behind.
          onPressed: () => mounted ? _edit(_draft!.withKindOf(before, kind)) : null,
        ),
      ),
    );
  }

  Future<void> _save() async {
    final sent = _draft!;
    setState(() {
      _hasTriedSave = true;
      _refusals = const {};
      _result = '';
    });
    if (problemsOf(sent).isNotEmpty) return _showSummary();
    setState(() => _isSaving = true);
    try {
      final version = await ref
          .read(providerApiProvider)
          .setHours(widget.branch.id, _version!, sent.toIntervals());
      if (!mounted) return;
      _onSaved(sent, version);
    } on ApiProblem catch (problem) {
      if (mounted) await _onRefused(sent, problem);
    } finally {
      if (mounted) setState(() => _isSaving = false);
    }
  }

  void _onSaved(HoursDraft sent, int version) {
    setState(() {
      _saved = sent;
      _version = version;
      _hasTriedSave = false;
      _isChangedElsewhere = false;
      _result = AppLocalizations.of(context).mpHoursSaved;
    });
    // Today's "add opening hours" and the live status's "Until closing" follow the new hours.
    ref.invalidate(branchScheduleProvider(widget.branch.id));
    ref.invalidate(branchesProvider);
  }

  Future<void> _onRefused(HoursDraft sent, ApiProblem problem) async {
    if (problem.status == _preconditionFailedStatus) return _reReadAfterConflict();
    if (problem.status == _badRequestStatus && problem.errors.isNotEmpty) {
      setState(
        () => _refusals = refusalsOf(sent, [for (final error in problem.errors) error.field]),
      );
      return _showSummary();
    }
    setState(() => _result = _failureTextOf(AppLocalizations.of(context), problem));
  }

  /// PO AC-m2.6: someone saved first. The edits stay; what the user didn't edit is brought up to
  /// date, and the next Save is over the version read now.
  Future<void> _reReadAfterConflict() async {
    setState(() => _isChangedElsewhere = true);
    // The banner is at the top, where a user who scrolled down to a day wouldn't see it.
    _scroll.jumpTo(0);
    final BranchSchedule latest;
    try {
      latest = await ref.read(providerApiProvider).branchSchedule(widget.branch.id);
    } on ApiProblem {
      return; // The next Save meets the 412 again and reads again.
    }
    if (!mounted) return;
    final read = HoursDraft.of(latest.regularHours);
    var draft = _draft!;
    for (final kind in editedKinds) {
      if (draft.isKindEqual(_saved!, kind)) draft = draft.withKindOf(read, kind);
    }
    setState(() {
      _saved = read;
      _version = latest.version;
      _draft = draft;
    });
  }

  void _reloadLatest() => setState(() {
    _draft = _saved;
    _isChangedElsewhere = false;
    _hasTriedSave = false;
    _refusals = const {};
  });

  /// UX SCR-MP-04: the summary takes focus at the top of the screen.
  void _showSummary() {
    // Called while mounted; the next frame comes before any tap that could close the screen.
    WidgetsBinding.instance.addPostFrameCallback((_) {
      _scroll.jumpTo(0);
      _summaryFocus.requestFocus();
    });
  }

  void _scrollTo(RangeKey key) {
    if (_rangeKeys[key]?.currentContext case final BuildContext context) {
      Scrollable.ensureVisible(context);
    }
  }

  /// The app's messenger outlives the screen: an Undo left on Today would edit a gone draft.
  /// Not in `dispose`, where the messenger can't be changed.
  void _onLeft() => _undoMessenger?.removeCurrentSnackBar();

  Future<void> _askToLeave() async {
    final strings = AppLocalizations.of(context);
    final navigator = Navigator.of(context);
    final isLeaving = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => AlertDialog(
        content: Text(strings.mpCommonUnsaved),
        actions: [
          // UX: focus starts on the safe choice.
          TextButton(
            autofocus: true,
            onPressed: () => Navigator.pop(dialogContext, false),
            child: Text(strings.mpCommonStay),
          ),
          TextButton(
            onPressed: () => Navigator.pop(dialogContext, true),
            child: Text(strings.mpCommonLeave),
          ),
        ],
      ),
    );
    // Navigator.pop doesn't ask PopScope again.
    if (isLeaving ?? false) navigator.pop();
  }
}

String _failureTextOf(AppLocalizations strings, ApiProblem problem) {
  if (isNoAccess(problem)) return strings.mpCommonNoAccess;
  if (problem == ApiProblem.network) return strings.mpCommonNetwork;
  if (problem.status == _tooManyRequestsStatus) return strings.mpCommonTryLater;
  return strings.genericError;
}

class _LoadFailed extends StatelessWidget {
  const _LoadFailed({required this.problem, required this.onRetry});

  final Object? problem;
  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final problem = this.problem;
    return Center(
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          Text(
            problem is ApiProblem && isNoAccess(problem)
                ? strings.mpCommonNoAccess
                : strings.mpCommonLoadFailed,
          ),
          TextButton(onPressed: onRetry, child: Text(strings.tryAgain)),
        ],
      ),
    );
  }
}
