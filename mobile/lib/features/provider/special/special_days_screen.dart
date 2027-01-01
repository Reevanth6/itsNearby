import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/api_reach.dart';
import '../../../core/faults/fault_words.dart';
import '../../../core/provider/provider_api.dart';
import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../common/load_failed.dart';
import '../hours/hours_screen.dart' show undoDuration;
import '../status/status_panels.dart';
import '../today/today_providers.dart';
import 'special_form_screen.dart';
import 'special_text.dart';

/// SCR-MP-04's holidays and special hours (ST-054 m2b2; UX SCR-MP-04 Special days; PO AC-m2.7,
/// AC-m2.10) for the branch Today chose: the rows from today on, each with Delete, and Add. Rows
/// wholly past aren't read (API-40.7), so they have no Delete. Nothing is queued offline.
class SpecialDaysScreen extends ConsumerStatefulWidget {
  const SpecialDaysScreen({super.key, required this.branch});

  final BranchSummary branch;

  @override
  ConsumerState<SpecialDaysScreen> createState() => _SpecialDaysScreenState();
}

class _SpecialDaysScreenState extends ConsumerState<SpecialDaysScreen> {
  /// The screen's own messenger: a delete's Undo goes with the route (m2b1's lesson).
  final _messenger = GlobalKey<ScaffoldMessengerState>();
  var _isBusy = false;

  /// The last change's line (UX N6: in the screen, announced).
  String _result = '';

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final languageCode = Localizations.localeOf(context).languageCode;
    final schedule = ref.watch(branchScheduleProvider(widget.branch.id));
    final isOffline = ref.watch(apiReachProvider.select((reach) => reach.isOffline));
    final branchName = schedule.value?.nameIn(languageCode) ?? widget.branch.nameIn(languageCode);
    final rows = schedule.value?.specialHours;
    return ScaffoldMessenger(
      key: _messenger,
      child: Scaffold(
        appBar: AppBar(title: Text(branchName)),
        body: switch (rows) {
          final List<ProviderSpecialHours> rows => _list(strings, rows, isOffline),
          null when schedule.hasError => LoadFailed(
            problem: schedule.error,
            onRetry: () => ref.invalidate(branchScheduleProvider(widget.branch.id)),
          ),
          null => const Center(child: CircularProgressIndicator()),
        },
        bottomNavigationBar: rows == null ? null : _addBar(strings, rows, isOffline),
      ),
    );
  }

  Widget _list(AppLocalizations strings, List<ProviderSpecialHours> rows, bool isOffline) =>
      ListView(
        padding: const EdgeInsets.all(16),
        children: [
          const OfflineBanner(),
          Text(strings.hoursSpecial, style: Theme.of(context).textTheme.titleMedium),
          if (rows.isEmpty) Text(strings.mpSpecialNone),
          for (final row in rows)
            _SpecialRow(
              entry: row.entry,
              onDelete: isOffline || _isBusy ? null : () => _delete(row),
            ),
          if (isOffline && rows.isNotEmpty) Text(strings.mpCommonNeedsConnection),
        ],
      );

  Widget _addBar(AppLocalizations strings, List<ProviderSpecialHours> rows, bool isOffline) =>
      SafeArea(
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            children: [
              Semantics(container: true, liveRegion: true, child: Text(_result)),
              FilledButton(
                style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48)),
                onPressed: isOffline || _isBusy ? null : () => _add(rows),
                child: Text(strings.mpSpecialAdd),
              ),
              if (isOffline) Text(strings.mpCommonNeedsConnection),
            ],
          ),
        ),
      );

  Future<void> _add(List<ProviderSpecialHours> rows) async {
    final strings = AppLocalizations.of(context);
    setState(() => _result = '');
    final isAdded = await Navigator.of(context).push(
      MaterialPageRoute<bool>(
        settings: const RouteSettings(name: AppScreens.specialDay),
        builder: (_) =>
            SpecialFormScreen(branch: widget.branch, rows: [for (final row in rows) row.entry]),
      ),
    );
    if (isAdded != true || !mounted) return;
    _onChanged(strings.mpSpecialAdded);
  }

  Future<void> _delete(ProviderSpecialHours row) async {
    final strings = AppLocalizations.of(context);
    final today = indiaDateOf(ref.read(serverClockProvider)());
    setState(() {
      _isBusy = true;
      _result = '';
    });
    try {
      await ref.read(providerApiProvider).removeSpecialHours(widget.branch.id, row.id);
      if (!mounted) return;
      _onChanged('');
      _showDeleted(strings, row.entry, hasStarted: hasStarted(row.entry, today));
    } on ApiProblem catch (problem) {
      if (!mounted) return;
      // The row may have gone or changed elsewhere: the list reads again.
      _onChanged(failureTextOf(strings, problem));
    } finally {
      if (mounted) setState(() => _isBusy = false);
    }
  }

  /// UX SCR-MP-04: "Deleted {dates}" with Undo for 10 s; a row that had started was ended early,
  /// and can't be put back (DEC-054).
  void _showDeleted(AppLocalizations strings, SpecialHoursEntry entry, {required bool hasStarted}) {
    _messenger.currentState!
      ..removeCurrentSnackBar()
      ..showSnackBar(
        hasStarted
            ? SnackBar(content: Text(strings.mpSpecialDeletedStarted))
            : SnackBar(
                content: Text(strings.mpSpecialDeleted(entryDatesOf(strings, entry))),
                duration: undoDuration,
                action: SnackBarAction(
                  label: strings.mpCommonUndo,
                  onPressed: () => _restore(entry),
                ),
              ),
      );
  }

  /// Undo adds the row again, as a new add with its own key (as the web does).
  Future<void> _restore(SpecialHoursEntry entry) async {
    final strings = AppLocalizations.of(context);
    final api = ref.read(providerApiProvider);
    setState(() => _isBusy = true);
    try {
      await api.addSpecialHours(widget.branch.id, entry, idempotencyKey: api.newIdempotencyKey());
      if (mounted) _onChanged(strings.mpSpecialRestored);
    } on ApiProblem catch (problem) {
      if (mounted) _onChanged(failureTextOf(strings, problem));
    } finally {
      if (mounted) setState(() => _isBusy = false);
    }
  }

  /// The list, Today's branch and the live status's "Until closing" read again.
  void _onChanged(String result) {
    setState(() => _result = result);
    ref.invalidate(branchScheduleProvider(widget.branch.id));
    ref.invalidate(branchesProvider);
  }
}

/// One row: its dates, the kind as text and icon, the hours, the note, and Delete.
class _SpecialRow extends StatelessWidget {
  const _SpecialRow({required this.entry, required this.onDelete});

  final SpecialHoursEntry entry;
  final VoidCallback? onDelete;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final dates = entryDatesOf(strings, entry);
    final note = entry.note;
    return ListTile(
      contentPadding: EdgeInsets.zero,
      leading: Icon(kindIconOf(entry.kind)),
      title: Text(dates),
      subtitle: Text([kindAndHoursOf(strings, entry), ?note].join('\n')),
      isThreeLine: note != null,
      trailing: IconButton(
        tooltip: strings.mpSpecialDelete(dates),
        icon: const Icon(Icons.delete_outline),
        onPressed: onDelete,
      ),
    );
  }
}
