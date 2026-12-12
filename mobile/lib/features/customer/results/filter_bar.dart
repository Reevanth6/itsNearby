import 'dart:async';

import 'package:material_ui/material_ui.dart';

import '../../../core/search/results_query.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'active_filters.dart';
import 'filter_sheet.dart';

/// Under the radius chips: "Filters", which opens the sheet, then each active filter with one tap
/// to remove it (01 §3.5, ST-036 design §11). Each change is another search.
class FilterBar extends StatelessWidget {
  const FilterBar({super.key, required this.query, required this.onChanged});

  final ResultsQuery query;
  final ValueChanged<ResultsQuery> onChanged;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return SingleChildScrollView(
      scrollDirection: Axis.horizontal,
      padding: const EdgeInsets.symmetric(horizontal: 16),
      child: Row(
        children: [
          ActionChip(
            avatar: const Icon(Icons.tune),
            label: Text(strings.resultsFilters),
            onPressed: () => unawaited(_openSheet(context)),
          ),
          for (final active in activeFilters(strings, query)) _chip(strings, active),
        ],
      ),
    );
  }

  /// One tap, the delete icon or a screen reader's double tap removes the filter.
  Widget _chip(AppLocalizations strings, ActiveFilter active) {
    void remove() => onChanged(active.without);
    return Padding(
      padding: const EdgeInsets.only(left: 8),
      child: Semantics(
        label: strings.resultsRemoveFilter(active.label),
        button: true,
        onTap: remove,
        excludeSemantics: true,
        child: InputChip(label: Text(active.label), onPressed: remove, onDeleted: remove),
      ),
    );
  }

  Future<void> _openSheet(BuildContext context) async {
    final choice = await showFilterSheet(context, query);
    if (choice == null || !context.mounted) return;
    // The same filters are the same search: the list stays as it is.
    onChanged(query.withFilters(choice.filters, choice.sort));
  }
}
