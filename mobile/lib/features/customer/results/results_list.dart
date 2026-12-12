import 'package:material_ui/material_ui.dart';

import '../../../core/notice_text.dart';
import '../../../core/search/results_query.dart';
import '../../../core/search/search_page.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'result_card_view.dart';
import 'result_skeletons.dart';
import 'results_controller.dart';
import 'results_problem.dart';

/// SCR-MC-05: the next page is asked for when the card this far from the end is built.
const prefetchDistance = 5;

/// What the list's buttons do; the screen owns the navigation and the controller.
class ResultsActions {
  const ResultsActions({
    required this.onNearEnd,
    required this.onRetry,
    required this.onWiden,
    required this.onSignIn,
    required this.onChangeArea,
  });

  /// A card near the end was built: ask for the next page (after the frame).
  final VoidCallback onNearEnd;

  /// "Show more results" and Try again.
  final VoidCallback onRetry;
  final void Function(int radiusKm) onWiden;
  final VoidCallback onSignIn;
  final VoidCallback onChangeArea;
}

/// One row of the list: the notices, a group's heading, a card, or the end.
sealed class ResultsItem {
  const ResultsItem();
}

final class NoticesItem extends ResultsItem {
  const NoticesItem(this.summary);

  final SearchSummary summary;
}

final class GroupHeadingItem extends ResultsItem {
  const GroupHeadingItem(this.kind, {required this.isNoneConfirmed});

  final ResultKind kind;

  /// Only potential sellers were found: "No provider has confirmed this item nearby" comes first.
  final bool isNoneConfirmed;
}

final class CardItem extends ResultsItem {
  const CardItem(this.card, this.index);

  final ResultCard card;
  final int index;
}

final class EndItem extends ResultsItem {
  const EndItem();
}

/// The rows, grouped as the API ranks them (SRCH-01.1: exact offers first, D002): a heading
/// wherever the kind changes.
List<ResultsItem> resultsItems(ResultsState state) {
  final summary = state.summary;
  final cards = state.cards;
  final isOnlyPotential = cards.every((card) => card.kind == ResultKind.potentialSeller);
  ResultKind? previousKind;
  return [
    if (summary != null) NoticesItem(summary),
    for (final (index, card) in cards.indexed) ...[
      if (card.kind != previousKind)
        GroupHeadingItem(previousKind = card.kind, isNoneConfirmed: isOnlyPotential && index == 0),
      CardItem(card, index),
    ],
    const EndItem(),
  ];
}

/// The cards with their notices, headings and end (SCR-MC-05).
class ResultsList extends StatelessWidget {
  const ResultsList({
    super.key,
    required this.state,
    required this.actions,
    required this.now,
    required this.controller,
  });

  final ResultsState state;
  final ResultsActions actions;
  final DateTime now;
  final ScrollController controller;

  @override
  Widget build(BuildContext context) {
    final items = resultsItems(state);
    final cardCount = state.cards.length;
    return ListView.builder(
      controller: controller,
      itemCount: items.length,
      itemBuilder: (context, position) => switch (items[position]) {
        NoticesItem(:final summary) => _Notices(summary: summary),
        GroupHeadingItem(:final kind, :final isNoneConfirmed) => _GroupHeading(
          kind: kind,
          isNoneConfirmed: isNoneConfirmed,
        ),
        CardItem(:final card, :final index) => () {
          // A lazy list builds a card only as it nears the screen, so building one of the last
          // [prefetchDistance] is the moment to ask for the next page. The screen asks after the
          // frame (design §10), as a provider can't change while widgets build.
          if (index >= cardCount - prefetchDistance) actions.onNearEnd();
          return ResultCardView(card: card, now: now);
        }(),
        EndItem() => _End(state: state, actions: actions),
      },
    );
  }
}

class _Notices extends StatelessWidget {
  const _Notices({required this.summary});

  final SearchSummary summary;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final notices = summary.notices;
    final isExpanded =
        summary.radiusExpandedFromKm != null || notices.contains(SearchNotice.radiusExpanded);
    final lines = [
      if (summary.placeFromQuery case final place?) strings.resultsPlaceFromQuery(place),
      // LOC-03.1: trust.expanded_radius.
      if (isExpanded) strings.resultsExpanded('${summary.radiusKm}'),
      if (notices.contains(SearchNotice.outsideCoverage)) strings.locationOutside,
      // UX-ST-10.
      if (notices.contains(SearchNotice.thirdPartyUnavailable)) strings.resultsThirdParty,
      if (summary.didYouMean case final offered?) strings.searchDidYouMean(offered.name),
    ];
    if (lines.isEmpty) return const SizedBox.shrink();
    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 8, 16, 0),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [for (final line in lines) NoticeText(line, isError: false)],
      ),
    );
  }
}

class _GroupHeading extends StatelessWidget {
  const _GroupHeading({required this.kind, required this.isNoneConfirmed});

  final ResultKind kind;
  final bool isNoneConfirmed;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final style = Theme.of(context).textTheme.titleSmall;
    final heading = switch (kind) {
      ResultKind.exactOffer => strings.resultsGroupExactOffer,
      ResultKind.provider => strings.resultsGroupProvider,
      ResultKind.potentialSeller => strings.resultsGroupPotentialSeller,
    };
    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 16, 8, 4),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          if (isNoneConfirmed)
            Semantics(header: true, child: Text(strings.resultsNoneConfirmed, style: style)),
          Row(
            children: [
              Expanded(
                child: Semantics(header: true, child: Text(heading, style: style)),
              ),
              if (kind == ResultKind.potentialSeller)
                Tooltip(
                  message: strings.resultsMaySellInfo,
                  triggerMode: TooltipTriggerMode.tap,
                  child: const SizedBox.square(dimension: 48, child: Icon(Icons.info_outline)),
                ),
            ],
          ),
        ],
      ),
    );
  }
}

/// The end of the list: the next page loading or failed, "Show more results", sign in at a guest's
/// 200, the signed-in cap, or the radius to widen to (SCR-MC-05).
class _End extends StatelessWidget {
  const _End({required this.state, required this.actions});

  final ResultsState state;
  final ResultsActions actions;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    Widget padded(Widget child) => Padding(
      padding: const EdgeInsets.all(16),
      child: Center(child: child),
    );
    return switch (state.status) {
      ResultsStatus.loadingMore when state.isSlow => ResultsProblem(
        state: state,
        onRetry: actions.onRetry,
      ),
      ResultsStatus.loadingMore => const ResultSkeletons(count: 2),
      ResultsStatus.signInRequired => padded(
        FilledButton(onPressed: actions.onSignIn, child: Text(strings.resultsSignIn)),
      ),
      ResultsStatus.shown when state.nextCursor != null => padded(
        OutlinedButton(onPressed: actions.onRetry, child: Text(strings.resultsMore)),
      ),
      ResultsStatus.shown => padded(_complete(strings)),
      _ => ResultsProblem(state: state, onRetry: actions.onRetry),
    };
  }

  Widget _complete(AppLocalizations strings) {
    if (state.cards.length >= signedInResultCap) {
      return Text(strings.resultsCap('$signedInResultCap'), textAlign: TextAlign.center);
    }
    final radiusKm = state.summary!.radiusKm;
    final wider = searchRadiiKm.where((km) => km > radiusKm).firstOrNull;
    if (wider == null) return Text(strings.resultsEnd(radiusKm.round()));
    return OutlinedButton(
      onPressed: () => actions.onWiden(wider),
      child: Text(strings.resultsWiden(wider)),
    );
  }
}
