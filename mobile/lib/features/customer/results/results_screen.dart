import 'dart:async';
import 'dart:convert';
import 'dart:math';

import 'package:flutter/scheduler.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/clock.dart';
import '../../../core/faults/fault_words.dart';
import '../../../core/location/location_store.dart';
import '../../../core/location/stored_location.dart';
import '../../../core/look/brand_bar.dart';
import '../../../core/look/header_panel.dart';
import '../../../core/search/results_query.dart';
import '../../../core/search/results_query_json.dart';
import '../../../core/search/search_page.dart';
import '../../../core/session.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../account/sign_in_screen.dart';
import '../location/location_chip.dart';
import '../location/location_picker_screen.dart';
import '../search/search_box_button.dart';
import 'card_contact_runner.dart';
import 'empty_results.dart';
import 'filter_bar.dart';
import 'result_skeletons.dart';
import 'results_controller.dart';
import 'results_list.dart';
import 'results_problem.dart';

const _barEndGap = 12.0;

/// SRCH-06.1: a list Android ended the app under comes back with its cards and place this long
/// after it was last used; an older one starts from the top.
const restoredListFor = Duration(minutes: 30);

/// SCR-MC-05 Search results, list first (D019) and with no map (ADR-13): the query, the location
/// chip, the radius, then the grouped cards (ST-036 design §1-§6). Each search, radius, area,
/// language or user is its own list; the route keeps this one's state and scroll while another
/// screen is on top, and Android's saved state brings them back after it ends the app
/// (SRCH-06.1, design §13).
// The engine finds the static route builder through its class, so both are marked.
@pragma('vm:entry-point')
class ResultsScreen extends ConsumerStatefulWidget {
  const ResultsScreen({super.key, required this.query});

  final ResultsQuery query;

  /// Pushed with `Navigator.restorablePush`, [arguments] being the query as JSON. Arguments that
  /// don't read (another app version's) open an empty search, which asks for words or an area.
  @pragma('vm:entry-point')
  static Route<void> route(BuildContext context, Object? arguments) => MaterialPageRoute(
    settings: const RouteSettings(name: AppScreens.results),
    builder: (_) =>
        ResultsScreen(query: resultsQueryFromJson(arguments) ?? const ResultsQuery(text: '')),
  );

  @override
  ConsumerState<ResultsScreen> createState() => _ResultsScreenState();
}

class _ResultsScreenState extends ConsumerState<ResultsScreen>
    with RestorationMixin, WidgetsBindingObserver {
  late ResultsQuery _query = widget.query;
  final _scrollController = ScrollController();
  SearchKey? _startedKey;

  // Kept in Android's saved state (design §13): the search once changed here, the cards loaded,
  // the scroll offset and when the list was last used.
  final _changedQuery = RestorableStringN(null);
  final _cardsLoaded = RestorableInt(0);
  final _scrollOffset = RestorableDouble(0);
  final _lastUsedMs = RestorableIntN(null);

  /// A list brought back within [restoredListFor]: the cards to load again and where it was.
  ({int cardCount, double offset})? _restoring;

  /// How many frames a restored list may take to settle at its place.
  static const _placeFramesMax = 10;

  /// A guest's list at 200 results, continued once they have signed in (design §4).
  ResultsState? _handOver;
  bool _isLoadMoreScheduled = false;

  @override
  String get restorationId => 'results';

  @override
  void restoreState(RestorationBucket? oldBucket, bool initialRestore) {
    registerForRestoration(_changedQuery, 'query');
    registerForRestoration(_cardsLoaded, 'cardsLoaded');
    registerForRestoration(_scrollOffset, 'scrollOffset');
    registerForRestoration(_lastUsedMs, 'lastUsedMs');
    final changedQuery = _changedQuery.value;
    if (changedQuery != null) _query = resultsQueryFromJsonText(changedQuery) ?? _query;
    final lastUsedMs = _lastUsedMs.value;
    final sinceUsed = lastUsedMs == null
        ? null
        : ref.read(clockProvider)().difference(DateTime.fromMillisecondsSinceEpoch(lastUsedMs));
    if (sinceUsed != null && !sinceUsed.isNegative && sinceUsed <= restoredListFor) {
      _restoring = (cardCount: _cardsLoaded.value, offset: _scrollOffset.value);
    } else {
      // From the top: the saved state says so too, all of it.
      _cardsLoaded.value = 0;
      _scrollOffset.value = 0;
      _lastUsedMs.value = null;
    }
  }

  @override
  void initState() {
    super.initState();
    WidgetsBinding.instance.addObserver(this);
  }

  /// The moment the app leaves the front counts as a use. Saved state is sent after a frame, and
  /// frames stop once the app is hidden, so it is noted while inactive, with a frame asked for.
  @override
  void didChangeAppLifecycleState(AppLifecycleState state) {
    if (state != AppLifecycleState.inactive) return;
    _markUsed();
    SchedulerBinding.instance.scheduleFrame();
  }

  @override
  void dispose() {
    WidgetsBinding.instance.removeObserver(this);
    _scrollController.dispose();
    _changedQuery.dispose();
    _cardsLoaded.dispose();
    _scrollOffset.dispose();
    _lastUsedMs.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    // An area chosen while the results show is searched from (design §2).
    ref.listen(locationProvider, (_, next) => _followChosenOrigin(next.value));
    final session = ref.watch(sessionProvider);
    final area = watchSearchArea(context, ref);
    final isAreaInBar = AreaButton.fitsInBar(context, area, endGap: _barEndGap);
    final panel = HeaderPanel(child: _searchHeader(area, hasAreaButton: !isAreaInBar));
    // Kept in view over the results; with large letters it would leave them no room, so it scrolls.
    final isPanelFixed = hasRoomBeside(context);
    final top = Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [if (!isPanelFixed) panel, _title()],
    );
    return Scaffold(
      appBar: BrandBar(
        actions: [
          if (isAreaInBar)
            Padding(
              padding: const EdgeInsetsDirectional.only(end: _barEndGap),
              child: AreaButton.inBar(area),
            ),
        ],
      ),
      body: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          if (isPanelFixed) panel,
          Expanded(
            // Until the stored session is known a signed-in search can't be told from a guest's.
            // In a list, as the skeletons are taller than a small screen.
            child: session is UnknownSession
                ? ListView(children: [top, const ResultSkeletons()])
                : CardContactRunner(key: ValueKey(_query), child: _results(session, top)),
          ),
        ],
      ),
    );
  }

  /// Under the logo, as the owner drew it: the search box, the area where the bar has no room for
  /// it, what is said of it, then the radius and the filters.
  Widget _searchHeader(SearchArea area, {required bool hasAreaButton}) => Column(
    crossAxisAlignment: CrossAxisAlignment.start,
    children: [
      Padding(
        padding: const EdgeInsets.fromLTRB(16, 8, 16, 4),
        child: SearchBoxButton(text: _query.text),
      ),
      if (hasAreaButton || area.notes.isNotEmpty)
        Padding(
          padding: const EdgeInsets.symmetric(horizontal: 16),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [if (hasAreaButton) AreaButton(area), ...area.notes],
          ),
        ),
      FilterBar(query: _query, onChanged: _searchInstead),
      const SizedBox(height: 4),
    ],
  );

  /// "Results for “samsung charger”", or the category's name.
  Widget _title() {
    final category = _query.category;
    return Padding(
      padding: const EdgeInsets.fromLTRB(16, 16, 16, 4),
      child: PageTitle(category?.name ?? AppLocalizations.of(context).resultsTitle(_query.text)),
    );
  }

  /// The results under [top], which scrolls away with them.
  Widget _results(Session session, Widget top) {
    final key = SearchKey(
      query: _query,
      languageCode: Localizations.localeOf(context).languageCode,
      userId: session is SignedInSession ? session.user.id : null,
    );
    final state = ref.watch(resultsProvider(key));
    ref.listen(resultsProvider(key), (_, next) => _noteCards(next));
    _startOnce(key);
    _restorePlaceOnce(state);
    final actions = ResultsActions(
      onNearEnd: () => _loadMoreAfterFrame(key),
      onRetry: () => ref.read(resultsProvider(key).notifier).retry(),
      onWiden: (radiusKm) => _searchInstead(_query.withRadius(radiusKm)),
      onSignIn: () => _signInForMore(state),
      onChangeArea: _openPicker,
      onSearchWithoutPlace: () => _searchInstead(_query.withQueryPlace(queryPlaceOff)),
      onTakeOffer: _takeOffer,
    );
    if (state.cards.isNotEmpty) {
      return NotificationListener<ScrollEndNotification>(
        onNotification: _noteScrolled,
        child: ResultsList(
          // Sign-in keeps the list where it was; another search starts at the top.
          key: ValueKey(_query),
          top: top,
          state: state,
          actions: actions,
          now: ref.watch(clockProvider)(),
          controller: _scrollController,
        ),
      );
    }
    return ListView(
      children: [
        top,
        switch (state.status) {
          ResultsStatus.loading when state.isSlow => Column(
            children: [
              ResultsProblem(state: state, onRetry: actions.onRetry),
              const ResultSkeletons(),
            ],
          ),
          ResultsStatus.loading => const ResultSkeletons(),
          ResultsStatus.shown => EmptyResults(
            summary: state.summary!,
            isFiltered: _query.filters != SearchFilters.none || _query.category != null,
            actions: actions,
          ),
          ResultsStatus.needsOrigin => NeedsArea(onChooseArea: _openPicker),
          _ => ResultsProblem(state: state, onRetry: actions.onRetry),
        },
      ],
    );
  }

  /// A list starts once, after the frame: a provider can't change while widgets build.
  void _startOnce(SearchKey key) {
    if (_startedKey == key) return;
    _startedKey = key;
    final handOver = key.userId == null ? null : _handOver;
    _handOver = null;
    final restoreCount = _restoring?.cardCount;
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted) {
        ref
            .read(resultsProvider(key).notifier)
            .start(handOver: handOver, restoreCount: restoreCount);
      }
    });
  }

  /// A restored list goes back to its place once its cards are in, after the frame.
  void _restorePlaceOnce(ResultsState state) {
    final restoring = _restoring;
    if (restoring == null || state.isWaiting) return;
    _restoring = null;
    _scrollTowardAfterFrame(restoring.offset, framesLeft: _placeFramesMax);
  }

  /// A lazily built list measures only what it has built, and corrects its offset once it builds
  /// the cards it had estimated: each jump is clamped to the list's extent then, and builds more.
  /// The jump repeats, a frame apart, until the place holds ([offset], or the end when fewer
  /// cards came back), for at most [framesLeft] frames.
  void _scrollTowardAfterFrame(double offset, {required int framesLeft}) {
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (!_scrollController.hasClients) return;
      final position = _scrollController.position;
      final place = min(offset, position.maxScrollExtent);
      if (position.pixels == place || framesLeft == 0) return;
      _scrollController.jumpTo(place);
      _scrollTowardAfterFrame(offset, framesLeft: framesLeft - 1);
    });
  }

  void _noteCards(ResultsState state) {
    if (state.cards.length == _cardsLoaded.value) return;
    _cardsLoaded.value = state.cards.length;
    _markUsed();
  }

  bool _noteScrolled(ScrollEndNotification notification) {
    _scrollOffset.value = notification.metrics.pixels;
    _markUsed();
    return false;
  }

  void _markUsed() => _lastUsedMs.value = ref.read(clockProvider)().millisecondsSinceEpoch;

  void _loadMoreAfterFrame(SearchKey key) {
    if (_isLoadMoreScheduled) return;
    _isLoadMoreScheduled = true;
    WidgetsBinding.instance.addPostFrameCallback((_) {
      _isLoadMoreScheduled = false;
      if (mounted) ref.read(resultsProvider(key).notifier).loadMore();
    });
  }

  Future<void> _signInForMore(ResultsState guestList) async {
    _handOver = guestList;
    final isSignedIn = await ensureSignedIn(context, ref);
    if (!isSignedIn) _handOver = null;
  }

  /// Another search in place of this one: a new list from the top (design §3), kept for when
  /// Android ends the app.
  void _searchInstead(ResultsQuery query) => setState(() {
    _query = query;
    _restoring = null;
    _changedQuery.value = jsonEncode(resultsQueryToJson(query));
    _scrollOffset.value = 0;
  });

  /// SRCH-03.2: a place runs the same words from it; a category opens its results from here.
  void _takeOffer(DidYouMean offered) => _searchInstead(switch (offered.kind) {
    DidYouMeanKind.location => _query.withQueryPlace(offered.id),
    DidYouMeanKind.category => _query.forOfferedCategory(
      SearchCategory(id: offered.id, name: offered.name),
    ),
  });

  void _openPicker() => unawaited(
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        settings: const RouteSettings(name: AppScreens.location),
        builder: (_) => const LocationPickerScreen(),
      ),
    ),
  );

  void _followChosenOrigin(StoredLocation? stored) {
    final origin = stored?.lastUsed?.point;
    if (origin == null || origin == _query.origin) return;
    _searchInstead(_query.withOrigin(origin));
  }
}
