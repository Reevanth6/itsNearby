import 'dart:async';
import 'dart:math';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/api_client.dart';
import '../../../core/error_reporting.dart';
import '../../../core/search/last_results.dart';
import '../../../core/search/results_query.dart';
import '../../../core/search/search_api.dart';
import '../../../core/search/search_page.dart';
import '../../../core/session.dart';

// The results list of one search (SCR-MC-05, ST-036 design §3-§4): its pages, its state and the
// request in flight. Requests run only in this controller's methods, never in `build`, so the
// app's automatic retry of failing providers never sends a refused search again (S-4).

/// UX-ST-01: past this without an answer the list says the connection is slow.
const slowSearchAfter = Duration(seconds: 8);

/// SRCH-X4: a signed-in user's list stops here; a guest's at 200, where the API asks for sign-in.
const signedInResultCap = 1000;

/// A list brought back after Android closed the app asks pages this long (API-01.4's most)…
const restoredPageLimit = 50;

/// …until it has this many cards again, or as many as it had (ST-036 design §13).
const restoredCardsMax = 100;

/// DEC-025 item 2: Try again after a 503 waits its `Retry-After` plus up to this much at random,
/// so phones refused together don't come back together.
const busyJitterMaxMilliseconds = 2000;

/// The random part of the wait after a 503; a test makes it fixed.
final busyJitterProvider = Provider<Duration Function()>((ref) {
  final random = Random();
  return () => Duration(milliseconds: random.nextInt(busyJitterMaxMilliseconds + 1));
});

enum ResultsStatus {
  /// The first page is being asked for.
  loading,

  /// The cards are shown and nothing is asked.
  shown,

  /// The next page is being asked for.
  loadingMore,

  /// 503: refused, not empty (DEC-025 item 2).
  busy,

  /// 429 (UX-ST-07).
  rateLimited,

  /// A guest at 200 results (SRCH-X4).
  signInRequired,

  /// The search needs an origin (DEC-016).
  needsOrigin,

  /// No connection.
  offline,

  /// No connection, and this search's first page kept from earlier is shown: no paging
  /// (ST-036 design §12).
  offlineKept,

  /// Anything else (UX-ST-03).
  failed,
}

/// What the first page said about the search as a whole.
class SearchSummary {
  SearchSummary.of(SearchPage page)
    : radiusKm = page.radiusKm,
      notices = page.notices,
      otherWords = page.otherWords,
      placeFromQuery = page.placeFromQuery,
      didYouMean = page.didYouMean,
      rental = page.rental,
      radiusExpandedFromKm = page.radiusExpandedFromKm;

  final num radiusKm;
  final List<SearchNotice> notices;
  final OtherWords? otherWords;
  final String? placeFromQuery;
  final DidYouMean? didYouMean;
  final RentalSearch? rental;
  final num? radiusExpandedFromKm;
}

const _unchanged = Object();

class ResultsState {
  const ResultsState({
    required this.status,
    this.cards = const [],
    this.summary,
    this.nextCursor,
    this.isSlow = false,
    this.canRetry = true,
    this.secondsUntilRetry,
    this.correlationId,
    this.keptAt,
  });

  final ResultsStatus status;
  final List<ResultCard> cards;

  /// Null until the first page has answered.
  final SearchSummary? summary;
  final String? nextCursor;

  /// The request in flight has waited [slowSearchAfter].
  final bool isSlow;

  /// False while a 503's or 429's wait runs.
  final bool canRetry;

  /// A 429's countdown, shown as mm:ss.
  final int? secondsUntilRetry;

  /// The failed request's, shown under "Details" (UX-ST-03).
  final String? correlationId;

  /// When the kept page shown offline was answered.
  final DateTime? keptAt;

  bool get isWaiting => status == ResultsStatus.loading || status == ResultsStatus.loadingMore;

  /// Every result there is has been loaded.
  bool get isComplete => summary != null && nextCursor == null && status == ResultsStatus.shown;

  ResultsState copyWith({
    ResultsStatus? status,
    List<ResultCard>? cards,
    SearchSummary? summary,
    Object? nextCursor = _unchanged,
    bool? isSlow,
    bool? canRetry,
    Object? secondsUntilRetry = _unchanged,
    Object? correlationId = _unchanged,
    Object? keptAt = _unchanged,
  }) => ResultsState(
    status: status ?? this.status,
    cards: cards ?? this.cards,
    summary: summary ?? this.summary,
    nextCursor: identical(nextCursor, _unchanged) ? this.nextCursor : nextCursor as String?,
    isSlow: isSlow ?? this.isSlow,
    canRetry: canRetry ?? this.canRetry,
    secondsUntilRetry: identical(secondsUntilRetry, _unchanged)
        ? this.secondsUntilRetry
        : secondsUntilRetry as int?,
    correlationId: identical(correlationId, _unchanged)
        ? this.correlationId
        : correlationId as String?,
    keptAt: identical(keptAt, _unchanged) ? this.keptAt : keptAt as DateTime?,
  );
}

/// One list per search key: a new search, radius, language or user is a new list from the top.
final resultsProvider = NotifierProvider.autoDispose
    .family<ResultsController, ResultsState, SearchKey>(ResultsController.new);

class ResultsController extends Notifier<ResultsState> {
  ResultsController(this.key);

  final SearchKey key;
  CancelToken? _request;
  Timer? _slowTimer;
  Timer? _waitTimer;
  bool _hasStarted = false;
  bool _hasRestartedForCursor = false;

  /// While a restored list is loading again: the number of cards it is to have.
  int? _restoreUpTo;

  @override
  ResultsState build() {
    ref.onDispose(_stop);
    return const ResultsState(status: ResultsStatus.loading);
  }

  /// Starts the list, once: from the first page, or from [handOver], a guest's list that sign-in
  /// at 200 results continues (design §4). [restoreCount] is the number of cards a list brought
  /// back after Android closed the app had; it loads that many again in long pages (design §13).
  void start({ResultsState? handOver, int? restoreCount}) {
    if (_hasStarted) return;
    _hasStarted = true;
    if (handOver == null) {
      if (restoreCount != null && restoreCount > searchPageSize) {
        _restoreUpTo = min(restoreCount, restoredCardsMax);
      }
      unawaited(_load(cursor: null));
      return;
    }
    state = handOver.copyWith(status: ResultsStatus.shown);
    loadMore();
  }

  /// The next page, unless one is being asked for, the list is complete or it is waiting to retry.
  void loadMore() {
    final cursor = state.nextCursor;
    if (state.status != ResultsStatus.shown || cursor == null) return;
    unawaited(_load(cursor: cursor));
  }

  /// Try again: the page that failed, or the slow request asked afresh.
  void retry() {
    final isSlowRequest = state.isWaiting && state.isSlow;
    if (!state.canRetry || (state.isWaiting && !isSlowRequest)) return;
    unawaited(_load(cursor: state.cards.isEmpty ? null : state.nextCursor));
  }

  Future<void> _load({required String? cursor}) async {
    _stop();
    final request = CancelToken();
    _request = request;
    // A first page starts from an empty list, a kept one shown offline included.
    state = cursor == null
        ? const ResultsState(status: ResultsStatus.loading)
        : state.copyWith(
            status: ResultsStatus.loadingMore,
            isSlow: false,
            canRetry: true,
            secondsUntilRetry: null,
            correlationId: null,
          );
    _slowTimer = Timer(slowSearchAfter, () => state = state.copyWith(isSlow: true));
    final outcome = await _fetch(cursor, request);
    final kept = outcome is SearchOffline && cursor == null && !request.isCancelled
        ? await ref.read(lastResultsProvider).keptFor(key)
        : null;
    // A newer request, or the screen closed: this answer is not shown.
    if (request.isCancelled) return;
    _slowTimer?.cancel();
    _request = null;
    if (kept == null) {
      _apply(outcome, cursor: cursor);
    } else {
      _showKept(kept);
    }
  }

  /// A signed-in user's search carries their token, refreshed once if the API answered it as a
  /// guest's (an expired token); it is never sent as a guest's when the token can't be had.
  Future<SearchOutcome> _fetch(String? cursor, CancelToken request) async {
    final api = ref.read(dioProvider);
    final session = ref.read(sessionProvider.notifier);
    SearchRequest requestWith(String? token) => SearchRequest(
      query: key.query,
      languageCode: key.languageCode,
      cursor: cursor,
      limit: _restoreUpTo == null ? searchPageSize : restoredPageLimit,
      accessToken: token,
    );
    try {
      final token = key.userId == null ? null : await session.accessToken();
      if (key.userId != null && token == null) return const SearchFailed();
      final outcome = await fetchSearchPage(api, requestWith(token), request);
      if (outcome is! SearchSignInRequired || token == null) return outcome;
      final refreshed = await session.refresh();
      if (refreshed == null) return outcome;
      return await fetchSearchPage(api, requestWith(refreshed), request);
    } on Object catch (error, stack) {
      // The token could not be had (the refresh failed for a reason that may pass).
      reportError(error, stack, "while getting a search's access token");
      return const SearchFailed();
    }
  }

  void _apply(SearchOutcome outcome, {required String? cursor}) {
    // A restore ends at its first page that isn't shown: Try again and later pages ask 20, as
    // any list's do (design §13).
    if (outcome is! SearchAnswered) _restoreUpTo = null;
    switch (outcome) {
      case SearchAnswered(:final page, :final answer):
        _show(page, isFirstPage: cursor == null);
        // Kept for when this search finds no connection (OD-13); an empty page is not.
        if (cursor == null && page.cards.isNotEmpty && _isAskersSession()) {
          unawaited(ref.read(lastResultsProvider).keep(key, answer));
        }
      case SearchBusy(:final retryAfter):
        state = state.copyWith(status: ResultsStatus.busy, canRetry: false);
        _waitTimer = Timer(retryAfter + ref.read(busyJitterProvider)(), () {
          state = state.copyWith(canRetry: true);
        });
      case SearchRateLimited(:final retryAfter):
        _countDown(retryAfter.inSeconds);
      case SearchSignInRequired():
        state = state.copyWith(status: ResultsStatus.signInRequired);
      case SearchInvalidCursor() when !_hasRestartedForCursor:
        // The cursor is over 30 minutes old: the list starts again once (design §4).
        _hasRestartedForCursor = true;
        state = const ResultsState(status: ResultsStatus.loading);
        unawaited(_load(cursor: null));
      case SearchNeedsOrigin():
        state = state.copyWith(status: ResultsStatus.needsOrigin);
      case SearchOffline():
        state = state.copyWith(status: ResultsStatus.offline);
      case SearchFailed(:final correlationId):
        state = state.copyWith(status: ResultsStatus.failed, correlationId: correlationId);
      case SearchInvalidCursor() || SearchCancelled():
        state = state.copyWith(status: ResultsStatus.failed);
    }
  }

  /// Adds a page; a card already listed (a document moved across the cursor) is left out.
  void _show(SearchPage page, {required bool isFirstPage}) {
    final listed = isFirstPage ? const <ResultCard>[] : state.cards;
    final listedKeys = {for (final card in listed) card.key};
    final added = [
      for (final card in page.cards)
        if (listedKeys.add(card.key)) card,
    ];
    if (!isFirstPage) _hasRestartedForCursor = false;
    final cards = [...listed, ...added];
    final restoreUpTo = _restoreUpTo;
    final isRestoring =
        restoreUpTo != null && page.nextCursor != null && cards.length < restoreUpTo;
    if (!isRestoring) _restoreUpTo = null;
    state = state.copyWith(
      // A list being restored stays waiting until it has its cards, so its place is set once.
      status: isRestoring ? ResultsStatus.loadingMore : ResultsStatus.shown,
      cards: cards,
      summary: isFirstPage ? SearchSummary.of(page) : null,
      nextCursor: page.nextCursor,
    );
    if (isRestoring) unawaited(_load(cursor: page.nextCursor));
  }

  /// Whether the session that asked is still the app's. A signed-in user's answer that comes after
  /// they signed out, before this list is closed, is not kept: it would land after the session's
  /// removal of their kept results and show under the next session (ST-036 S-4).
  bool _isAskersSession() => switch (ref.read(sessionProvider)) {
    SignedInSession(:final user) => user.id == key.userId,
    _ => key.userId == null,
  };

  /// The page kept from earlier, with when it was answered; nothing more can be asked offline.
  void _showKept(KeptResults kept) {
    state = ResultsState(
      status: ResultsStatus.offlineKept,
      cards: kept.page.cards,
      summary: SearchSummary.of(kept.page),
      keptAt: kept.keptAt,
    );
  }

  /// 429: "Try again in mm:ss", counting down; Try again works when it ends (UX-ST-07).
  void _countDown(int seconds) {
    state = state.copyWith(
      status: ResultsStatus.rateLimited,
      canRetry: seconds <= 0,
      secondsUntilRetry: max(seconds, 0),
    );
    if (seconds <= 0) return;
    var secondsLeft = seconds;
    _waitTimer = Timer.periodic(const Duration(seconds: 1), (timer) {
      secondsLeft--;
      if (secondsLeft == 0) timer.cancel();
      state = state.copyWith(secondsUntilRetry: secondsLeft, canRetry: secondsLeft == 0);
    });
  }

  void _stop() {
    _request?.cancel();
    _request = null;
    _slowTimer?.cancel();
    _waitTimer?.cancel();
  }
}
