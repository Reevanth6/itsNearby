import 'package:material_ui/material_ui.dart';

import '../../../core/search/search_suggestions.dart';
import '../../../l10n/generated/app_localizations.dart';

/// "In Whitefield · Use my location instead" while typing (SRCH-03.1, DEC-104): where the search of
/// the typed words would start from, said by TalkBack when it comes. A large text puts the button
/// under the name.
class TypedPlace extends StatelessWidget {
  const TypedPlace({super.key, required this.place, required this.onUseMyLocation});

  final Suggestion place;
  final VoidCallback onUseMyLocation;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Padding(
      padding: const EdgeInsetsDirectional.fromSTEB(16, 8, 16, 0),
      child: Wrap(
        crossAxisAlignment: WrapCrossAlignment.center,
        children: [
          Semantics(
            liveRegion: true,
            child: Text(
              strings.searchInPlace(place.text),
              style: Theme.of(context).textTheme.titleSmall,
            ),
          ),
          TextButton(onPressed: onUseMyLocation, child: Text(strings.resultsUseMyLocation)),
        ],
      ),
    );
  }
}
