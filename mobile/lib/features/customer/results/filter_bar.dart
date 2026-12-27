import 'dart:async';

import 'package:material_ui/material_ui.dart';

import '../../../core/look/brand_bar.dart';
import '../../../core/search/results_query.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'active_filters.dart';
import 'filter_sheet.dart';
import 'radius_chips.dart';

/// Under the search box (SCR-MC-05): the radius chips, which scroll, with "Filters" always in view
/// at their end; large letters give each its line. Then the active filters, each with one tap to
/// remove it (01 §3.5, ST-036 design §11). Each change is another search.
class FilterBar extends StatelessWidget {
  const FilterBar({super.key, required this.query, required this.onChanged});

  final ResultsQuery query;
  final ValueChanged<ResultsQuery> onChanged;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final radius = RadiusChips(
      radiusKm: query.radiusKm,
      onChanged: (radiusKm) => onChanged(query.withRadius(radiusKm)),
    );
    final filters = Padding(
      padding: const EdgeInsets.symmetric(horizontal: 16),
      child: ActionChip(
        avatar: const Icon(Icons.tune),
        label: Text(strings.resultsFilters),
        onPressed: () => unawaited(_openSheet(context)),
      ),
    );
    final active = activeFilters(strings, query);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        if (hasRoomBeside(context))
          Row(
            children: [
              Expanded(child: radius),
              filters,
            ],
          )
        else ...[
          radius,
          filters,
        ],
        if (active.isNotEmpty)
          SingleChildScrollView(
            scrollDirection: Axis.horizontal,
            padding: const EdgeInsets.symmetric(horizontal: 16),
            child: Row(spacing: 8, children: [for (final filter in active) _chip(strings, filter)]),
          ),
      ],
    );
  }

  /// One tap, the delete icon or a screen reader's double tap removes the filter.
  Widget _chip(AppLocalizations strings, ActiveFilter active) {
    void remove() => onChanged(active.without);
    return Semantics(
      label: strings.resultsRemoveFilter(active.label),
      button: true,
      onTap: remove,
      excludeSemantics: true,
      child: InputChip(label: Text(active.label), onPressed: remove, onDeleted: remove),
    );
  }

  Future<void> _openSheet(BuildContext context) async {
    final choice = await showFilterSheet(context, query);
    if (choice == null || !context.mounted) return;
    // The same filters are the same search: the list stays as it is.
    onChanged(query.withFilters(choice.filters, choice.sort));
  }
}
