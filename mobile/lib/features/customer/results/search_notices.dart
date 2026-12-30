import 'package:material_ui/material_ui.dart';

import '../../../core/notice_text.dart';
import '../../../core/search/search_page.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'results_controller.dart';

/// What the API says about the search it ran (LOC-03.1, LOC-01.6, SRCH-03, SRCH-X2, DEC-110),
/// above the cards or in the empty state, with the two choices a reader can make about it (ST-036
/// design §11): search without the place the words name, or take what "Did you mean" offers.
class SearchNotices extends StatelessWidget {
  const SearchNotices({
    super.key,
    required this.summary,
    required this.hasCards,
    required this.onSearchWithoutPlace,
    required this.onTakeOffer,
  });

  final SearchSummary summary;

  /// "Searched up to N km" only says something when there are cards to look at (as the web).
  final bool hasCards;

  /// "Use my location instead": the same words from the origin on screen (SRCH-03.1).
  final VoidCallback onSearchWithoutPlace;

  /// SRCH-03.2: offered, never applied unless taken.
  final void Function(DidYouMean offered) onTakeOffer;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final notices = summary.notices;
    final isExpanded =
        summary.radiusExpandedFromKm != null || notices.contains(SearchNotice.radiusExpanded);
    final children = [
      if (summary.otherWords case final words? when hasCards)
        NoticeText(strings.resultsOtherWords(words.typed, words.shown), isError: false),
      if (summary.placeFromQuery case final place?) ...[
        NoticeText(strings.resultsPlaceFromQuery(place), isError: false),
        _Choice(text: strings.resultsUseMyLocation, onPressed: onSearchWithoutPlace),
      ],
      if (summary.didYouMean case final offered?)
        _Choice(
          text: strings.searchDidYouMean(offered.name),
          onPressed: () => onTakeOffer(offered),
        ),
      // RENT-09 (ST-113): homes found are businesses. The empty state says it itself.
      if (summary.rental case final rental? when rental.category == null && hasCards)
        NoticeText(strings.resultsRentalHomeFound, isError: false),
      // LOC-03.1: trust.expanded_radius.
      if (isExpanded && hasCards)
        NoticeText(strings.resultsExpanded('${summary.radiusKm}'), isError: false),
      if (notices.contains(SearchNotice.outsideCoverage))
        NoticeText(strings.locationOutside(strings.appName), isError: false),
      // UX-ST-10.
      if (notices.contains(SearchNotice.thirdPartyUnavailable))
        NoticeText(strings.resultsThirdParty, isError: false),
    ];
    if (children.isEmpty) return const SizedBox.shrink();
    return Column(crossAxisAlignment: CrossAxisAlignment.start, children: children);
  }
}

/// A choice about the search, as a link-like button at least 48 dp tall (UX-A11Y).
class _Choice extends StatelessWidget {
  const _Choice({required this.text, required this.onPressed});

  final String text;
  final VoidCallback onPressed;

  @override
  Widget build(BuildContext context) => Align(
    alignment: AlignmentDirectional.centerStart,
    child: TextButton(
      style: TextButton.styleFrom(padding: EdgeInsets.zero, minimumSize: const Size(48, 48)),
      onPressed: onPressed,
      child: Text(text, textAlign: TextAlign.start),
    ),
  );
}
