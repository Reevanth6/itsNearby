import 'package:material_ui/material_ui.dart';

import '../../../core/notice_text.dart';
import '../../../core/search/results_query.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../all_categories_screen.dart';
import 'results_controller.dart';
import 'results_list.dart';
import 'search_notices.dart';

/// No exact offer, provider or potential seller (SCR-MC-05 empty state): what can help, "Did you
/// mean", a wider radius, another area, the categories.
class EmptyResults extends StatelessWidget {
  const EmptyResults({super.key, required this.summary, required this.actions});

  final SearchSummary summary;
  final ResultsActions actions;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final radiusKm = summary.radiusKm;
    final wider = searchRadiiKm.where((km) => km > radiusKm).firstOrNull;
    return Padding(
      padding: const EdgeInsets.all(16),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Semantics(
            header: true,
            child: Text(
              strings.resultsEmpty(radiusKm.round()),
              style: Theme.of(context).textTheme.titleMedium,
            ),
          ),
          SearchNotices(
            summary: summary,
            hasCards: false,
            onSearchWithoutPlace: actions.onSearchWithoutPlace,
            onTakeOffer: actions.onTakeOffer,
          ),
          Text(strings.resultsEmptyHelp),
          const SizedBox(height: 12),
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
                onPressed: () =>
                    Navigator.of(context)
                        .push(MaterialPageRoute<void>(builder: (_) => const AllCategoriesScreen())),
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
