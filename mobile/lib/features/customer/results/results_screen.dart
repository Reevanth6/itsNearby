import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/clock.dart';
import '../../../core/location/location_store.dart';
import '../../../core/location/stored_location.dart';
import '../../../core/search/results_query.dart';
import '../../../core/search/search_page.dart';
import '../../../core/session.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../account/sign_in_screen.dart';
import '../location/location_chip.dart';
import '../location/location_picker_screen.dart';
import 'empty_results.dart';
import 'filter_bar.dart';
import 'radius_chips.dart';
import 'result_skeletons.dart';
import 'results_controller.dart';
import 'results_list.dart';
import 'results_problem.dart';

/// SCR-MC-05 Search results, list first (D019) and with no map (ADR-13): the query, the location
/// chip, the radius, then the grouped cards (ST-036 design §1-§6). Each search, radius, area,
/// language or user is its own list; the route keeps this one's state and scroll while another
/// screen is on top (SRCH-06.1).
class ResultsScreen extends ConsumerStatefulWidget {
  const ResultsScreen({super.key, required this.query});

  final ResultsQuery query;

  @override
  ConsumerState<ResultsScreen> createState() => _ResultsScreenState();
}

class _ResultsScreenState extends ConsumerState<ResultsScreen> {
  late ResultsQuery _query = widget.query;
  final _scrollController = ScrollController();
  SearchKey? _startedKey;

  /// A guest's list at 200 results, continued once they have signed in (design §4).
  ResultsState? _handOver;
  bool _isLoadMoreScheduled = false;

  @override
  void dispose() {
    _scrollController.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    // An area chosen while the results show is searched from (design §2).
    ref.listen(locationProvider, (_, next) => _followChosenOrigin(next.value));
    final session = ref.watch(sessionProvider);
    final category = _query.category;
    return Scaffold(
      appBar: AppBar(
        title: Text(category == null ? strings.resultsTitle(_query.text) : category.name),
      ),
      body: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          const Padding(padding: EdgeInsets.symmetric(horizontal: 16), child: LocationChip()),
          RadiusChips(
            radiusKm: _query.radiusKm,
            onChanged: (radiusKm) => _searchInstead(_query.withRadius(radiusKm)),
          ),
          FilterBar(query: _query, onChanged: _searchInstead),
          Expanded(
            // Until the stored session is known a signed-in search can't be told from a guest's.
            // In a list, as the skeletons are taller than a small screen.
            child: session is UnknownSession
                ? ListView(children: const [ResultSkeletons()])
                : _results(session),
          ),
        ],
      ),
    );
  }

  Widget _results(Session session) {
    final key = SearchKey(
      query: _query,
      languageCode: Localizations.localeOf(context).languageCode,
      userId: session is SignedInSession ? session.user.id : null,
    );
    final state = ref.watch(resultsProvider(key));
    _startOnce(key);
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
      return ResultsList(
        // Sign-in keeps the list where it was; another search starts at the top.
        key: ValueKey(_query),
        state: state,
        actions: actions,
        now: ref.watch(clockProvider)(),
        controller: _scrollController,
      );
    }
    return ListView(
      children: [
        switch (state.status) {
          ResultsStatus.loading when state.isSlow => Column(
            children: [
              ResultsProblem(state: state, onRetry: actions.onRetry),
              const ResultSkeletons(),
            ],
          ),
          ResultsStatus.loading => const ResultSkeletons(),
          ResultsStatus.shown => EmptyResults(summary: state.summary!, actions: actions),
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
    WidgetsBinding.instance.addPostFrameCallback((_) {
      if (mounted) ref.read(resultsProvider(key).notifier).start(handOver: handOver);
    });
  }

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

  /// Another search in place of this one: a new list from the top (design §3).
  void _searchInstead(ResultsQuery query) => setState(() => _query = query);

  /// SRCH-03.2: a place runs the same words from it; a category opens its results from here.
  void _takeOffer(DidYouMean offered) => _searchInstead(switch (offered.kind) {
    DidYouMeanKind.location => _query.withQueryPlace(offered.id),
    DidYouMeanKind.category => _query.forOfferedCategory(
      SearchCategory(id: offered.id, name: offered.name),
    ),
  });

  void _openPicker() => unawaited(
    Navigator.of(context)
        .push(MaterialPageRoute<void>(builder: (_) => const LocationPickerScreen())),
  );

  void _followChosenOrigin(StoredLocation? stored) {
    final origin = stored?.lastUsed?.point;
    if (origin == null || origin == _query.origin) return;
    setState(() => _query = _query.withOrigin(origin));
  }
}
