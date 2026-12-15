import 'package:material_ui/material_ui.dart';

import '../../../l10n/generated/app_localizations.dart';

/// UX-ST-01: 6 card skeletons while the first page loads, fewer under the cards for the next page.
/// Read out once as "Searching…", not card by card.
class ResultSkeletons extends StatelessWidget {
  const ResultSkeletons({super.key, this.count = 6});

  final int count;

  @override
  Widget build(BuildContext context) {
    final color = Theme.of(context).colorScheme.surfaceContainerHighest;
    return Semantics(
      label: AppLocalizations.of(context).resultsLoading,
      liveRegion: true,
      child: ExcludeSemantics(
        child: Column(
          children: [
            for (var index = 0; index < count; index++)
              Container(
                height: 96,
                margin: const EdgeInsets.symmetric(horizontal: 16, vertical: 6),
                decoration: BoxDecoration(color: color, borderRadius: BorderRadius.circular(12)),
              ),
          ],
        ),
      ),
    );
  }
}
