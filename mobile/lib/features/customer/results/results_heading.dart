import 'package:material_ui/material_ui.dart';

import '../../../core/look/brand_bar.dart';
import '../../../core/search/results_query.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'results_controller.dart';

/// Over the results (ST-097): a category's name, and how many there are. The words searched for
/// stand in the box above, so for them it shows only the number once it is known; a screen reader
/// hears "Results for “bulb”" with it as the page opens.
class ResultsHeading extends StatelessWidget {
  const ResultsHeading({super.key, required this.query, this.state});

  final ResultsQuery query;

  /// Null until it is known who searches.
  final ResultsState? state;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final muted = Theme.of(context).textTheme.bodySmall;
    final count = _countText(strings);
    final category = query.category;
    if (category != null) {
      return Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          PageTitle(category.name),
          if (count != null) Text(count, style: muted),
        ],
      );
    }
    final title = strings.resultsTitle(query.text);
    return Semantics(
      header: true,
      namesRoute: true,
      label: [title, ?count].join(', '),
      excludeSemantics: true,
      child: Text(count ?? title, style: muted),
    );
  }

  /// "2 results within 5 km", or "More than 20 results within 5 km" while there are more to show.
  /// Null with none: the empty page says so itself.
  String? _countText(AppLocalizations strings) {
    final state = this.state;
    final summary = state?.summary;
    if (state == null || summary == null || state.cards.isEmpty) return null;
    final count = state.cards.length;
    final radiusKm = summary.radiusKm.round();
    return state.nextCursor == null
        ? strings.resultsCount(count, radiusKm)
        : strings.resultsCountMore(count, radiusKm);
  }
}
