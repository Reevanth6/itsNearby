import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/search/search_suggestions.dart';
import 'package:itsnearby/features/customer/results/results_screen.dart';
import 'package:itsnearby/features/customer/search/search_box_button.dart';
import 'package:itsnearby/features/customer/search/search_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../support/identity_api.dart';
import '../support/recent_searches.dart';
import '../support/search_input.dart';
import '../support/test_app.dart';

// SCR-MC-04 search input: suggestions as the user types (API-20.2, SRCH-01.2, DEC-020). What shows
// before that has a file of its own.

void main() {
  testWidgets('asks once typing pauses, in the app language, and lists the suggestions in their '
      'groups (SRCH-01.2, DEC-020)', (tester) async {
    final adapter = suggestionsApi();
    await openSearch(tester, adapter, recents: ['plumber near me', 'electrician']);

    await tester.enterText(find.byType(TextField), ' pl ');
    await tester.pump(suggestionDelay - const Duration(milliseconds: 1));
    expect(suggestionAsks(adapter), isEmpty);
    // A guest's matching recents on this phone show at once.
    expect(shownSuggestions(tester), ['Recent searches', 'plumber near me']);

    await tester.pump(const Duration(milliseconds: 1));
    await tester.pumpAndSettle();

    expect(suggestionAsks(adapter).single.queryParameters, {'q': 'pl', 'lang': 'en'});
    expect(suggestionAsks(adapter).single.headers.containsKey('Authorization'), isFalse);
    expect(shownSuggestions(tester), [
      'Recent searches',
      'plumber near me',
      'Categories',
      'Plumbing',
      'Products',
      'Plumbo taps',
      'Places',
      'Plumbers Lane',
    ]);
    // NFR-11.1: 48 dp touch targets.
    expect(
      tester.getSize(find.widgetWithText(ListTile, 'Plumbing')).height,
      greaterThanOrEqualTo(48),
    );
  });

  testWidgets('a recent search the API suggests too shows once', (tester) async {
    await openSearch(
      tester,
      suggestionsApi({
        'suggestions': [suggestionAnswer('Plumber near me', 'CATEGORY')],
        'didYouMean': null,
      }),
      recents: ['plumber near me'],
    );

    await typeSearch(tester, 'plu');

    expect(shownSuggestions(tester), ['Recent searches', 'plumber near me']);
  });

  testWidgets('asks nothing for 1 letter, but does for 1 Kannada letter (SRCH-01.2)', (
    tester,
  ) async {
    final adapter = suggestionsApi();
    await openSearch(tester, adapter, recents: ['plumber']);

    await typeSearch(tester, 'p');
    expect(suggestionAsks(adapter), isEmpty);
    expect(shownSuggestions(tester), isEmpty);

    await typeSearch(tester, 'ನ');
    expect(suggestionAsks(adapter).single.queryParameters, {'q': 'ನ', 'lang': 'en'});
  });

  testWidgets('"Did you mean" shows first, and choosing it searches that spelling (SRCH-01.2)', (
    tester,
  ) async {
    final store = await openSearch(
      tester,
      suggestionsApi({
        'suggestions': [suggestionAnswer('Plumbing', 'CATEGORY')],
        'didYouMean': suggestionAnswer('plumber', 'CATEGORY'),
      }),
    );

    await typeSearch(tester, 'plumbr');

    expect(shownSuggestions(tester), ['Did you mean plumber?', 'Categories', 'Plumbing']);
    final spelling = tester.widget<ListTile>(find.byType(ListTile).first).title! as Text;
    final bold = (spelling.textSpan! as TextSpan).children![1] as TextSpan;
    expect(bold.text, 'plumber');
    expect(bold.style!.fontWeight, FontWeight.bold);

    await tester.tap(find.text('Did you mean plumber?', findRichText: true));
    await tester.pumpAndSettle();

    await leaveResultsFor(tester, 'plumber');
    expect(typedSearch(tester), 'plumber');
    expect(store.texts, ['plumber']);
  });

  testWidgets('the place the words name shows first, and the search can leave it out (SRCH-03.1)', (
    tester,
  ) async {
    final adapter = suggestionsApi({
      'suggestions': [suggestionAnswer('Plumbing', 'CATEGORY')],
      'didYouMean': null,
      'place': suggestionAnswer('Whitefield', 'LOCALITY'),
    });
    final store = await openSearch(tester, adapter);
    await typeSearch(tester, 'plumber in whitefield');
    expect(shownSuggestions(tester), [
      'In Whitefield',
      'Use my location instead',
      'Categories',
      'Plumbing',
    ]);
    // WCAG 4.1.3: TalkBack says the place when it comes.
    expect(
      find.ancestor(
        of: find.text('In Whitefield'),
        matching: find.byWidgetPredicate(
          (widget) => widget is Semantics && widget.properties.liveRegion == true,
        ),
      ),
      findsOneWidget,
    );

    await tester.tap(find.text('Use my location instead'));
    await tester.pumpAndSettle();

    final search = adapter.requests.lastWhere((request) => request.path == '/v1/search');
    expect(search.queryParameters, containsPair('q', 'plumber in whitefield'));
    expect(search.queryParameters, containsPair('queryPlace', 'OFF'));
    expect(store.texts, ['plumber in whitefield']);
  });

  testWidgets('a search keeps the place its words name unless told otherwise', (tester) async {
    final adapter = suggestionsApi();
    await openSearch(tester, adapter);
    await tester.enterText(find.byType(TextField), 'plumber in whitefield');

    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();

    final search = adapter.requests.lastWhere((request) => request.path == '/v1/search');
    expect(search.queryParameters.containsKey('queryPlace'), isFalse);
  });

  testWidgets('choosing a suggestion fills the box and searches it, kept on this phone for a '
      'guest (ENG-02)', (tester) async {
    final store = await openSearch(tester, suggestionsApi(), recents: ['electrician']);
    await typeSearch(tester, 'pl');

    await tester.tap(find.text('Plumbing'));
    await tester.pumpAndSettle();

    await leaveResultsFor(tester, 'Plumbing');
    expect(typedSearch(tester), 'Plumbing');
    final selection = tester.widget<TextField>(find.byType(TextField)).controller!.selection;
    expect(selection, const TextSelection.collapsed(offset: 8));
    expect(store.texts, ['Plumbing', 'electrician']);
  });

  testWidgets('the keyboard\'s search key searches the text; a blank one does nothing', (
    tester,
  ) async {
    final store = await openSearch(tester, suggestionsApi());

    await tester.enterText(find.byType(TextField), '   ');
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();
    expect(find.byType(ResultsScreen), findsNothing);
    expect(store.writes, isEmpty);

    await tester.enterText(find.byType(TextField), '  geyser   repair ');
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();

    await leaveResultsFor(tester, 'geyser   repair');
    expect(typedSearch(tester), 'geyser   repair');
    // Spaces collapse as the server keeps a search.
    expect(store.texts, ['geyser repair']);
  });

  testWidgets('typing past hides the older suggestions and cancels their ask (CS-42)', (
    tester,
  ) async {
    final held = Completer<Object?>();
    final adapter = FakeHttpAdapter(
      respond: (request) =>
          request.queryParameters['q'] == 'plu' ? held.future : plumbingSuggestions,
    );
    await openSearch(tester, adapter);
    await typeSearch(tester, 'pl');
    expect(find.text('Plumbing'), findsOneWidget);

    await tester.enterText(find.byType(TextField), 'plu');
    await tester.pump();
    expect(find.text('Plumbing'), findsNothing);
    await tester.pump(suggestionDelay);
    await typeSearch(tester, 'plum');

    expect(suggestionAsks(adapter)[1].cancelToken!.isCancelled, isTrue);
    held.complete(plumbingSuggestions);
  });

  testWidgets('the clear button empties the box, and the recent searches show again', (
    tester,
  ) async {
    await openSearch(tester, suggestionsApi(), recents: ['electrician']);
    await typeSearch(tester, 'pl');

    await tester.tap(find.byTooltip('Clear search text'));
    await tester.pumpAndSettle();

    expect(typedSearch(tester), isEmpty);
    expect(find.byTooltip('Clear search text'), findsNothing);
    expect(shownRecents(tester), ['electrician']);
  });

  testWidgets('suggestions that fail are hidden silently; the search still works (SCR-MC-04)', (
    tester,
  ) async {
    await openSearch(tester, suggestionsApi(problem(503, 'unavailable')));

    await typeSearch(tester, 'pl');
    expect(shownSuggestions(tester), isEmpty);
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();

    expect(find.text('Results for “pl”'), findsOneWidget);
  });

  testWidgets('leaving the screen cancels an ask still waiting for its answer (CS-42)', (
    tester,
  ) async {
    final held = Completer<Object?>();
    final adapter = FakeHttpAdapter(
      respond: (request) => request.path == suggestionsPath ? held.future : null,
    );
    await openSearch(tester, adapter);
    await tester.enterText(find.byType(TextField), 'pl');
    await tester.pump(suggestionDelay);

    await tester.pageBack();
    await tester.pumpAndSettle();

    expect(find.byType(SearchScreen), findsNothing);
    expect(suggestionAsks(adapter).single.cancelToken!.isCancelled, isTrue);
    held.complete(plumbingSuggestions);
  });

  testWidgets('a signed-in user\'s ask carries their token; their recents are the account\'s '
      '(API-20.2, API-30.7)', (tester) async {
    DateTime now() => tester.binding.clock.now();
    final api = FakeIdentityApi(now);
    api.answers[suggestionsPath] = (_) => {
      'suggestions': [
        suggestionAnswer('plumber near me', 'RECENT'),
        suggestionAnswer('Plumbing', 'CATEGORY'),
      ],
      'didYouMean': null,
    };
    api.answers['/v1/me/search-history'] = (_) => {
      'items': [
        {'id': 'h-1', 'queryText': 'plumber near me', 'searchedAt': '2026-12-08T09:00:00Z'},
      ],
    };
    // A guest's searches left on this phone are not the account's (merging them is ST-072).
    final store = FakeRecentSearchStore.holding(['plumbing tools']);
    final container = testContainer(
      api.adapter,
      store: FakeSessionStore(refreshToken: 'refresh-0'),
      recentSearchStore: store,
      clock: now,
    );
    addTearDown(container.dispose);
    await pumpApp(tester, container);
    await tester.tap(find.byType(SearchBoxButton));
    await tester.pumpAndSettle();
    expect(shownRecents(tester), ['plumber near me']);

    await typeSearch(tester, 'plu');

    expect(
      api.requestsTo(suggestionsPath).single.headers['Authorization'],
      'Bearer access-for-refresh-1',
    );
    expect(shownSuggestions(tester), [
      'Recent searches',
      'plumber near me',
      'Categories',
      'Plumbing',
    ]);

    await tester.tap(find.text('Plumbing'));
    await tester.pumpAndSettle();
    // The server records a signed-in user's search when Results asks for it (ST-035).
    expect(store.writes, isEmpty);
  });

  testWidgets('speaks Kannada: asks in Kannada and shows Kannada in a Kannada font (NFR-11)', (
    tester,
  ) async {
    final adapter = suggestionsApi({
      'suggestions': [suggestionAnswer('ನಲ್ಲಿ ರಿಪೇರಿ', 'CATEGORY', locale: 'kn')],
      'didYouMean': suggestionAnswer('ನಲ್ಲಿ', 'CATEGORY', locale: 'kn'),
    });
    await openSearch(tester, adapter, locale: const Locale('kn'));

    await typeSearch(tester, 'ನಲಿ');

    expect(suggestionAsks(adapter).single.queryParameters, {'q': 'ನಲಿ', 'lang': 'kn'});
    expect(shownSuggestions(tester), ['ನೀವು ಹುಡುಕಿದ್ದು ನಲ್ಲಿ ಆಗಿತ್ತೇ?', 'ವರ್ಗಗಳು', 'ನಲ್ಲಿ ರಿಪೇರಿ']);
    expect(tester.widget<Text>(find.text('ನಲ್ಲಿ ರಿಪೇರಿ')).locale, const Locale('kn'));
  });
}
