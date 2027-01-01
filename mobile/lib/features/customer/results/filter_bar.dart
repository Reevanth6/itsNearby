import 'dart:async';

import 'package:material_ui/material_ui.dart';

import '../../../core/search/results_query.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'active_filters.dart';
import 'filter_sheet.dart';

/// Under the search box (SCR-MC-05, ST-097): "Filters" and the four choices people reach for first,
/// in a row that scrolls. Then the other active filters, each with one tap to remove it (01 §3.5,
/// ST-036 design §11). Each change is another search.
class FilterBar extends StatelessWidget {
  const FilterBar({super.key, required this.query, required this.onChanged});

  final ResultsQuery query;
  final ValueChanged<ResultsQuery> onChanged;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final active = activeFilters(strings, query);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        SingleChildScrollView(
          // Where it was scrolled to is kept when the header is built anew in another list.
          key: const PageStorageKey('quick-filters'),
          scrollDirection: Axis.horizontal,
          padding: const EdgeInsets.symmetric(horizontal: 16),
          child: Row(
            spacing: 8,
            children: [
              _filtersButton(context, strings),
              Semantics(
                label: strings.resultsQuick,
                container: true,
                explicitChildNodes: true,
                child: Row(spacing: 8, children: _quickChoices(strings)),
              ),
            ],
          ),
        ),
        if (active.isNotEmpty)
          SingleChildScrollView(
            scrollDirection: Axis.horizontal,
            padding: const EdgeInsets.symmetric(horizontal: 16),
            child: Row(spacing: 8, children: [for (final filter in active) _chip(strings, filter)]),
          ),
      ],
    );
  }

  Widget _filtersButton(BuildContext context, AppLocalizations strings) {
    final count = filtersOnCount(query);
    return ActionChip(
      avatar: const Icon(Icons.tune),
      label: Text(count == 0 ? strings.resultsFilters : strings.resultsFiltersOn(count)),
      onPressed: () => unawaited(_openSheet(context)),
    );
  }

  /// A second tap takes one off.
  List<Widget> _quickChoices(AppLocalizations strings) {
    final filters = query.filters;
    Widget choice(String label, ResultsQuery Function({required bool isOn}) change, bool isOn) =>
        FilterChip(
          label: Text(label),
          selected: isOn,
          onSelected: (isChosen) => onChanged(change(isOn: isChosen)),
        );
    Widget order(String label, SearchSort sort) => choice(
      label,
      ({required isOn}) => query.withFilters(filters, isOn ? sort : SearchSort.relevance),
      query.sort == sort,
    );
    return [
      choice(
        strings.hoursOpenNow,
        ({required isOn}) => query.withFilters(filters.withOpenNowOnly(isOn: isOn), query.sort),
        filters.isOpenNowOnly,
      ),
      order(strings.resultsQuickNearest, SearchSort.distance),
      order(strings.resultsQuickPriceLow, SearchSort.priceLow),
      choice(
        strings.resultsQuickVerified,
        ({required isOn}) => query.withFilters(filters.withVerifiedOnly(isOn: isOn), query.sort),
        filters.isVerifiedOnly,
      ),
    ];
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
    onChanged(query.withRadius(choice.radiusKm).withFilters(choice.filters, choice.sort));
  }
}
