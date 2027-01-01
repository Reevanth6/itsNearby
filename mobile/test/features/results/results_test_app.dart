import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/location/location.dart';
import 'package:itsnearby/core/search/last_results.dart';
import 'package:itsnearby/core/session.dart';
import 'package:itsnearby/core/session_store.dart';
import 'package:itsnearby/features/customer/location/locality_search.dart';
import 'package:itsnearby/features/customer/results/result_card_view.dart';
import 'package:itsnearby/features/customer/search/search_box_button.dart';
import 'package:itsnearby/features/customer/search/search_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/identity_api.dart';
import '../../support/location.dart';
import '../../support/location_app.dart';
import '../../support/test_app.dart';

// The results screen (ST-036) opened the way a user opens it: the home's search box, a search.

/// A card of API-20.1's answer: [kind]'s required fields, numbered by [number].
Map<String, Object?> resultCard(
  int number, {
  String kind = 'EXACT_OFFER',
  Map<String, Object?> changes = const {},
}) => {
  'resultKind': kind,
  'group': switch (kind) {
    'EXACT_OFFER' => 'NAMED',
    'PROVIDER' => 'BUSINESS',
    _ => 'MAY_SELL',
  },
  if (kind == 'EXACT_OFFER') 'offerId': 'offer-$number',
  if (kind == 'EXACT_OFFER') 'title': 'Bulb $number' else 'name': 'Shop $number',
  'branchId': 'branch-$number',
  'locationType': 'STOREFRONT',
  'distanceKm': 1.5,
  'categories': <Object>[],
  'isVerifiedProvider': false,
  'managementStatus': 'MANAGED',
  ...changes,
};

/// Cards [from] to [to], inclusive, all exact offers.
List<Map<String, Object?>> resultCards(int from, int to) => [
  for (var number = from; number <= to; number++) resultCard(number),
];

/// API-20.1's answer.
Map<String, Object?> resultsPage(
  List<Object?> results, {
  String? next,
  num radiusKm = 5,
  num? expandedFromKm,
  List<String> notices = const [],
  Map<String, Object?> query = const {},
}) => {
  'query': query,
  'location': {'radiusKm': radiusKm, 'radiusExpandedFromKm': expandedFromKm},
  'results': results,
  'nextCursor': next,
  'notices': notices,
};

/// A session store whose stored session is read only when [held] completes: until then the app
/// doesn't know who uses it.
class HeldSessionStore extends FakeSessionStore {
  HeldSessionStore(this.held);

  final Completer<void> held;

  @override
  Future<String?> readRefreshToken() async {
    await held.future;
    return super.readRefreshToken();
  }
}

/// Room for several cards under the header: a list builds only those near the screen.
void useTallScreen(WidgetTester tester) {
  tester.view.physicalSize = const Size(800, 900);
  tester.view.devicePixelRatio = 1;
  addTearDown(tester.view.reset);
}

class ResultsApp {
  ResultsApp._(this.tester, this.adapter, this.identity, this.container);

  final WidgetTester tester;
  final FakeHttpAdapter adapter;
  final FakeIdentityApi identity;
  final ProviderContainer container;

  /// The home, with [area] as the last used (Koramangala unless given), signed in when
  /// [signedInAs] names a refresh token, and searches answered by [answer].
  static Future<ResultsApp> open(
    WidgetTester tester, {
    required FutureOr<Object?> Function(RequestOptions request) answer,
    bool hasArea = true,
    Choice? area,
    String? signedInAs,
    bool hasProviderOnboarding = false,
    SessionStore? sessionStore,
    FutureOr<Object?> approximate = const {'locality': null, 'attribution': null},
    Locale locale = const Locale('en'),
    LastResultsStore? lastResultsStore,
    DateTime Function()? clock,
  }) async {
    final now = clock ?? () => locationNow;
    final identity = FakeIdentityApi(now)..hasProviderOnboarding = hasProviderOnboarding;
    // Typing asks for suggestions (ST-033): none here.
    identity.answers['/v1/search/suggestions'] = (_) => {
      'suggestions': <Object>[],
      'didYouMean': null,
    };
    final adapter = identity.adapter
      ..searchAnswer = answer
      ..approximateAreaAnswer = approximate;
    final container = testContainer(
      adapter,
      store: sessionStore ?? FakeSessionStore(refreshToken: signedInAs),
      locationStore: FakeLocationStore(
        kept: hasArea ? keptLocation(lastUsed: area ?? koramangala) : null,
      ),
      lastResultsStore: lastResultsStore,
      clock: now,
    );
    addTearDown(container.dispose);
    await pumpApp(tester, container, locale: locale);
    return ResultsApp._(tester, adapter, identity, container);
  }

  /// Types [text] in the search screen, opened from the page's search box unless it is there
  /// already, and searches it.
  Future<void> search(String text) async {
    if (find.byType(SearchScreen).evaluate().isEmpty) {
      await tester.tap(find.byType(SearchBoxButton));
      await tester.pumpAndSettle();
    }
    await tester.enterText(find.byType(TextField), text);
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await settle();
  }

  /// Pumps until the answer is shown: a signed-in search gets its token first, through timers that
  /// no frame waits for, so `pumpAndSettle` alone can stop before the answer comes.
  Future<void> settle() async {
    for (var step = 0; step < 5; step++) {
      await tester.pump(const Duration(milliseconds: 20));
    }
    await tester.pumpAndSettle();
  }

  List<RequestOptions> get searches => [
    for (final request in adapter.requests)
      if (request.path == '/v1/search') request,
  ];

  /// Signs in while sign-in is open, as its screen would, and goes back with true.
  Future<void> signInFromSheet() async {
    // Started, then pumped: its requests' timers are the test's fake ones, which only pumps move.
    final signingIn = container
        .read(sessionProvider.notifier)
        .signInWithCode('challenge-1', '123456');
    await tester.pumpAndSettle();
    await signingIn;
    tester.state<NavigatorState>(find.byType(Navigator)).pop(true);
    await tester.pumpAndSettle();
  }
}

/// The titles of the cards built, in order.
List<String> cardTitles(WidgetTester tester) => [
  for (final card in tester.widgetList<ResultCardView>(find.byType(ResultCardView)))
    card.card.title,
];

/// A group heading, which screen readers read as a heading.
Finder resultsHeading(String text) => find.descendant(
  of: find.byWidgetPredicate((widget) => widget is Semantics && widget.properties.header == true),
  matching: find.text(text),
);

/// Scrolls the results list (not the quick choices) until [finder] shows.
Future<void> scrollResultsTo(
  WidgetTester tester,
  Finder finder,
  double delta, {
  int maxScrolls = 50,
}) => tester.scrollUntilVisible(
  finder,
  delta,
  maxScrolls: maxScrolls,
  scrollable: find
      .byWidgetPredicate(
        (widget) => widget is Scrollable && widget.axisDirection == AxisDirection.down,
      )
      .last,
);

/// In the open picker, finds [locality] with the area search and chooses it.
Future<void> chooseInPicker(WidgetTester tester, ResultsApp app, String locality) async {
  app.identity.answers['/v1/localities'] = (_) => {
    'items': [koramangalaJson, vinayakaLayoutJson],
  };
  await tester.enterText(find.byType(TextField), locality.substring(0, 4));
  await tester.pump(localitySearchDebounce);
  await tester.pumpAndSettle();
  await tester.tap(find.text(locality).last);
  await tester.pumpAndSettle();
}
