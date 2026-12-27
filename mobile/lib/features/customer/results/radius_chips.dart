import 'package:material_ui/material_ui.dart';

import '../../../core/search/results_query.dart';
import '../../../l10n/generated/app_localizations.dart';

/// SCR-MC-05 `RadiusSelector` (LOC-03): Auto lets the search widen on its own; a chosen radius
/// stops it there (LOC-03.1).
class RadiusChips extends StatelessWidget {
  const RadiusChips({super.key, required this.radiusKm, required this.onChanged});

  /// Null for Auto.
  final int? radiusKm;
  final ValueChanged<int?> onChanged;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    Widget chip(int? km, String label) => Padding(
      padding: const EdgeInsets.only(right: 8),
      child: ChoiceChip(
        label: Text(label),
        selected: radiusKm == km,
        onSelected: (_) {
          if (radiusKm != km) onChanged(km);
        },
      ),
    );
    return Semantics(
      label: strings.resultsRadius,
      container: true,
      child: SingleChildScrollView(
        // Where it was scrolled to is kept when the header is built anew in another list.
        key: const PageStorageKey('radius'),
        scrollDirection: Axis.horizontal,
        padding: const EdgeInsetsDirectional.only(start: 16, top: 4, bottom: 4),
        child: Row(
          children: [
            chip(null, strings.resultsRadiusAuto),
            for (final km in searchRadiiKm) chip(km, strings.resultsKm('$km')),
          ],
        ),
      ),
    );
  }
}
