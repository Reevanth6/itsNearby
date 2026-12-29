import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/search/recent_searches.dart';
import '../../../core/search/search_suggestions.dart';
import '../../../core/session.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'typed_place.dart';

/// What the search screen lists under the input (SCR-MC-04): the recent searches while it is
/// empty, else the suggestions for its text in their groups, after the place it names
/// (SRCH-03.1) and "Did you mean". A guest's matching recents on this phone show at once; the API's
/// suggestions once typing pauses.
class SuggestionList extends ConsumerWidget {
  const SuggestionList({
    super.key,
    required this.typed,
    required this.asked,
    required this.onChoose,
    required this.onUseMyLocation,
  });

  /// The text in the input, trimmed.
  final String typed;

  /// The text the API's suggestions were asked for; they show only while it is still [typed].
  final String asked;

  final ValueChanged<String> onChoose;

  /// Searches what is typed from the chip's area, not from the place it names.
  final VoidCallback onUseMyLocation;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final listed = _listed(context, ref).inGroupOrder();
    final didYouMean = listed.didYouMean;
    final place = listed.place;
    return ListView(
      children: [
        if (place != null) TypedPlace(place: place, onUseMyLocation: onUseMyLocation),
        if (didYouMean != null) _DidYouMean(suggestion: didYouMean, onChoose: onChoose),
        for (final kind in SuggestionKind.values)
          ..._group(context, kind, [
            for (final suggestion in listed.suggestions)
              if (suggestion.kind == kind) suggestion,
          ]),
      ],
    );
  }

  Suggestions _listed(BuildContext context, WidgetRef ref) {
    final recents = ref.watch(recentSearchListProvider);
    if (typed.isEmpty) {
      return Suggestions(
        suggestions: [
          for (final recent in recents.take(recentSearchesShown)) Suggestion.recent(recent.text),
        ],
      );
    }
    if (!isLongEnoughToSuggest(typed)) return Suggestions.none;
    // A signed-in user's matching recents come in the API's answer (API-20.2).
    final isGuest = ref.watch(sessionProvider) is GuestSession;
    final query = (text: asked, languageCode: Localizations.localeOf(context).languageCode);
    final answer = asked == typed ? ref.watch(suggestionsProvider(query)).value : null;
    return withRecentSearches(
      answer ?? Suggestions.none,
      isGuest ? matchingRecentSearches(typed, recents) : const [],
    );
  }

  List<Widget> _group(BuildContext context, SuggestionKind kind, List<Suggestion> suggestions) {
    if (suggestions.isEmpty) return const [];
    return [
      Padding(
        padding: const EdgeInsetsDirectional.fromSTEB(16, 16, 16, 4),
        child: Semantics(
          header: true,
          child: Text(
            _groupName(AppLocalizations.of(context), kind),
            style: Theme.of(context).textTheme.titleSmall,
          ),
        ),
      ),
      for (final suggestion in suggestions)
        ListTile(
          leading: Icon(_groupIcon(kind)),
          title: Text(suggestion.text, locale: Locale(suggestion.languageCode)),
          onTap: () => onChoose(suggestion.text),
        ),
    ];
  }

  static String _groupName(AppLocalizations strings, SuggestionKind kind) => switch (kind) {
    SuggestionKind.recent => strings.searchGroupRecent,
    SuggestionKind.category => strings.searchGroupCategory,
    SuggestionKind.brand => strings.searchGroupBrand,
    SuggestionKind.locality => strings.searchGroupLocality,
  };

  static IconData _groupIcon(SuggestionKind kind) => switch (kind) {
    SuggestionKind.recent => Icons.history,
    SuggestionKind.category => Icons.category_outlined,
    SuggestionKind.brand => Icons.sell_outlined,
    SuggestionKind.locality => Icons.place_outlined,
  };
}

/// "Did you mean {text}?" with the spelling in bold, in its own language's font (SRCH-01.2).
class _DidYouMean extends StatelessWidget {
  const _DidYouMean({required this.suggestion, required this.onChoose});

  /// Stands in for the spelling, to find where the translation puts it.
  static const _marker = '\u{FFFC}';

  final Suggestion suggestion;
  final ValueChanged<String> onChoose;

  @override
  Widget build(BuildContext context) {
    final sentence = AppLocalizations.of(context).searchDidYouMean(_marker);
    final at = sentence.indexOf(_marker);
    return ListTile(
      leading: const Icon(Icons.spellcheck),
      title: Text.rich(
        TextSpan(
          children: [
            TextSpan(text: sentence.substring(0, at)),
            TextSpan(
              text: suggestion.text,
              style: TextStyle(
                fontWeight: FontWeight.bold,
                locale: Locale(suggestion.languageCode),
              ),
            ),
            TextSpan(text: sentence.substring(at + _marker.length)),
          ],
        ),
      ),
      onTap: () => onChoose(suggestion.text),
    );
  }
}
