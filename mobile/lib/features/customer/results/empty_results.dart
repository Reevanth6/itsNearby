import 'package:material_ui/material_ui.dart';

import '../../../core/notice_text.dart';
import '../../../core/search/results_query.dart';
import '../../../core/search/search_page.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../all_categories_screen.dart';
import 'results_controller.dart';
import 'results_list.dart';
import 'search_notices.dart';

/// No exact offer, provider or potential seller (SCR-MC-05 empty state): what can help, "Did you
/// mean", a wider radius, another area, the categories.
class EmptyResults extends StatelessWidget {
  const EmptyResults({
    super.key,
    required this.summary,
    required this.isFiltered,
    required this.actions,
  });

  final SearchSummary summary;

  /// Then the filter may be why, so nothing is said of what is nearby.
  final bool isFiltered;
  final ResultsActions actions;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final radiusKm = summary.radiusKm;
    final wider = searchRadiiKm.where((km) => km > radiusKm).firstOrNull;
    // RENT-09 (ST-113, DEC-090): nobody nearby rents it out yet, and single homes are never listed.
    final rental = isFiltered ? null : summary.rental;
    final (title, help) = switch (rental) {
      null => (strings.resultsEmpty(radiusKm.round()), [strings.resultsEmptyHelp]),
      RentalSearch(category: final category?) => (
        strings.resultsNoRentalItem(category),
        [strings.resultsLookedWithin(radiusKm.round())],
      ),
      _ => (
        strings.resultsNoRentalHome,
        [strings.resultsLookedWithin(radiusKm.round()), strings.resultsRentalHomeNote],
      ),
    };
    return Padding(
      padding: const EdgeInsets.all(16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Semantics(
            header: true,
            child: Text(title, style: Theme.of(context).textTheme.titleMedium),
          ),
          SearchNotices(
            summary: summary,
            hasCards: false,
            onSearchWithoutPlace: actions.onSearchWithoutPlace,
            onTakeOffer: actions.onTakeOffer,
          ),
          for (final line in help) ...[Text(line), const SizedBox(height: 12)],
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              if (wider != null)
                OutlinedButton(
                  onPressed: () => actions.onWiden(wider),
                  child: Text(strings.resultsWiden(wider)),
                ),
              OutlinedButton(
                onPressed: actions.onChangeArea,
                child: Text(strings.resultsChangeArea),
              ),
              OutlinedButton(
                onPressed: () => Navigator.restorablePush(context, AllCategoriesScreen.route),
                child: Text(strings.browseCategories),
              ),
            ],
          ),
        ],
      ),
    );
  }
}

/// The API needs an origin for this search (DEC-016): choose an area, then it runs.
class NeedsArea extends StatelessWidget {
  const NeedsArea({super.key, required this.onChooseArea});

  final VoidCallback onChooseArea;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Padding(
      padding: const EdgeInsets.all(16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          NoticeText(strings.resultsNeedsArea, isError: false),
          const SizedBox(height: 8),
          FilledButton(onPressed: onChooseArea, child: Text(strings.locationPicker)),
        ],
      ),
    );
  }
}
