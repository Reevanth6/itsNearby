import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/search/search_suggestions.dart';
import 'package:itsnearby/features/customer/results/results_screen.dart';
import 'package:itsnearby/features/customer/search/search_box_button.dart';
import 'package:itsnearby/features/customer/search/search_screen.dart';
import 'package:itsnearby/features/customer/search/suggestion_list.dart';
import 'package:material_ui/material_ui.dart';

import '../support/identity_api.dart';
import '../support/recent_searches.dart';
import '../support/test_app.dart';

// SCR-MC-04 search input: suggestions as the user types (API-20.2, SRCH-01.2, DEC-020) and the
// recent searches while it is empty (ENG-02).

const _hint = 'Search a product, service or shop';
const _path = '/v1/search/suggestions';

Map<String, Object?> _suggestion(String text, String kind, {String locale = 'en'}) => {
  'text': text,
  'kind': kind,
  'id': kind == 'RECENT' ? null : 'id-$text',
  'locale': locale,
};

/// Plumbing's suggestions, in an order the screen must regroup.
const _plumbing = {
  'suggestions': [
    {'text': 'Plumbers Lane', 'kind': 'LOCALITY', 'id': 'locality-1', 'locale': 'en'},
    {'text': 'Plumbing', 'kind': 'CATEGORY', 'id': 'category-1', 'locale': 'en'},
    {'text': 'Plumbo taps', 'kind': 'BRAND', 'id': 'brand-1', 'locale': 'en'},
  ],
  'didYouMean': null,
};

/// The API answering [suggestions] to every ask for suggestions.
FakeHttpAdapter _api([Object? suggestions = _plumbing]) =>
    FakeHttpAdapter(respond: (request) => request.path == _path ? suggestions : null);

List<RequestOptions> _asks(FakeHttpAdapter adapter) => [
  for (final request in adapter.requests)
    if (request.path == _path) request,
];

/// The home with a guest's [recents] on this phone, then its search box tapped.
Future<FakeRecentSearchStore> _openSearch(
  WidgetTester tester,
  FakeHttpAdapter adapter, {
  List<String> recents = const [],
  Locale locale = const Locale('en'),
}) async {
  final store = FakeRecentSearchStore.holding(recents);
  final container = testContainer(adapter, recentSearchStore: store);
  addTearDown(container.dispose);
  await pumpApp(tester, container, locale: locale);
  await tester.tap(find.byType(SearchBoxButton));
  await tester.pumpAndSettle();
  return store;
}

Future<void> _type(WidgetTester tester, String text) async {
  await tester.enterText(find.byType(TextField), text);
  await tester.pump(suggestionDelay);
  await tester.pumpAndSettle();
}

/// What the list shows, top to bottom: group headings and suggestions.
List<String> _shown(WidgetTester tester) => [
  for (final text in tester.widgetList<Text>(
    find.descendant(of: find.byType(SuggestionList), matching: find.byType(Text)),
  ))
    text.data ?? text.textSpan!.toPlainText(),
];

String _typed(WidgetTester tester) =>
    tester.widget<TextField>(find.byType(TextField)).controller!.text;

void main() {
  testWidgets('the home\'s search box opens the search screen, ready to type (SCR-MC-04)', (
    tester,
  ) async {
    await _openSearch(tester, _api());

    expect(find.byType(SearchScreen), findsOneWidget);
    final field = tester.widget<TextField>(find.byType(TextField));
    expect(field.autofocus, isTrue);
    expect(field.textInputAction, TextInputAction.search);
    expect(find.widgetWithText(TextField, _hint), findsOneWidget);
    expect(find.byTooltip('Clear search text'), findsNothing);
  });

  testWidgets('a screen reader hears the home\'s search box as a button that opens the screen', (
    tester,
  ) async {
    // Disposed on every path, before the end-of-test check (a tear-down would run after it).
    final semantics = tester.ensureSemantics();
    try {
      final container = testContainer(_api(), recentSearchStore: FakeRecentSearchStore.holding([]));
      addTearDown(container.dispose);
      await pumpApp(tester, container);

      expect(
        tester.getSemantics(find.bySemanticsLabel(_hint)),
        isSemantics(label: _hint, isButton: true, hasTapAction: true, isTextField: false),
      );
      tester.semantics.tap(find.semantics.byLabel(_hint));
      await tester.pumpAndSettle();

      expect(find.byType(SearchScreen), findsOneWidget);
    } finally {
      semantics.dispose();
    }
  });

  testWidgets('while the box is empty, a guest\'s newest 5 recent searches show (ENG-02)', (
    tester,
  ) async {
    await _openSearch(tester, _api(), recents: ['one', 'two', 'three', 'four', 'five', 'six']);

    expect(_shown(tester), ['Recent searches', 'one', 'two', 'three', 'four', 'five']);
  });

  testWidgets('choosing a recent search searches it again, moving it to the top', (tester) async {
    final store = await _openSearch(tester, _api(), recents: ['plumber', 'electrician']);

    await tester.tap(find.text('electrician'));
    await tester.pumpAndSettle();

    await leaveResultsFor(tester, 'electrician');
    expect(_typed(tester), 'electrician');
    expect(store.texts, ['electrician', 'plumber']);
  });

  testWidgets('asks once typing pauses, in the app language, and lists the suggestions in their '
      'groups (SRCH-01.2, DEC-020)', (tester) async {
    final adapter = _api();
    await _openSearch(tester, adapter, recents: ['plumber near me', 'electrician']);

    await tester.enterText(find.byType(TextField), ' pl ');
    await tester.pump(suggestionDelay - const Duration(milliseconds: 1));
    expect(_asks(adapter), isEmpty);
    // A guest's matching recents on this phone show at once.
    expect(_shown(tester), ['Recent searches', 'plumber near me']);

    await tester.pump(const Duration(milliseconds: 1));
    await tester.pumpAndSettle();

    expect(_asks(adapter).single.queryParameters, {'q': 'pl', 'lang': 'en'});
    expect(_asks(adapter).single.headers.containsKey('Authorization'), isFalse);
    expect(_shown(tester), [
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
    await _openSearch(
      tester,
      _api({
        'suggestions': [_suggestion('Plumber near me', 'CATEGORY')],
        'didYouMean': null,
      }),
      recents: ['plumber near me'],
    );

    await _type(tester, 'plu');

    expect(_shown(tester), ['Recent searches', 'plumber near me']);
  });

  testWidgets('asks nothing for 1 letter, but does for 1 Kannada letter (SRCH-01.2)', (
    tester,
  ) async {
    final adapter = _api();
    await _openSearch(tester, adapter, recents: ['plumber']);

    await _type(tester, 'p');
    expect(_asks(adapter), isEmpty);
    expect(_shown(tester), isEmpty);

    await _type(tester, 'ನ');
    expect(_asks(adapter).single.queryParameters, {'q': 'ನ', 'lang': 'en'});
  });

  testWidgets('"Did you mean" shows first, and choosing it searches that spelling (SRCH-01.2)', (
    tester,
  ) async {
    final store = await _openSearch(
      tester,
      _api({
        'suggestions': [_suggestion('Plumbing', 'CATEGORY')],
        'didYouMean': _suggestion('plumber', 'CATEGORY'),
      }),
    );

    await _type(tester, 'plumbr');

    expect(_shown(tester), ['Did you mean plumber?', 'Categories', 'Plumbing']);
    final spelling = tester.widget<ListTile>(find.byType(ListTile).first).title! as Text;
    final bold = (spelling.textSpan! as TextSpan).children![1] as TextSpan;
    expect(bold.text, 'plumber');
    expect(bold.style!.fontWeight, FontWeight.bold);

    await tester.tap(find.text('Did you mean plumber?', findRichText: true));
    await tester.pumpAndSettle();

    await leaveResultsFor(tester, 'plumber');
    expect(_typed(tester), 'plumber');
    expect(store.texts, ['plumber']);
  });

  testWidgets('the place the words name shows first, and the search can leave it out (SRCH-03.1)', (
    tester,
  ) async {
    final adapter = _api({
      'suggestions': [_suggestion('Plumbing', 'CATEGORY')],
      'didYouMean': null,
      'place': _suggestion('Whitefield', 'LOCALITY'),
    });
    final store = await _openSearch(tester, adapter);
    await _type(tester, 'plumber in whitefield');
    expect(_shown(tester), ['In Whitefield', 'Use my location instead', 'Categories', 'Plumbing']);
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
    final adapter = _api();
    await _openSearch(tester, adapter);
    await tester.enterText(find.byType(TextField), 'plumber in whitefield');

    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();

    final search = adapter.requests.lastWhere((request) => request.path == '/v1/search');
    expect(search.queryParameters.containsKey('queryPlace'), isFalse);
  });

  testWidgets('choosing a suggestion fills the box and searches it, kept on this phone for a '
      'guest (ENG-02)', (tester) async {
    final store = await _openSearch(tester, _api(), recents: ['electrician']);
    await _type(tester, 'pl');

    await tester.tap(find.text('Plumbing'));
    await tester.pumpAndSettle();

    await leaveResultsFor(tester, 'Plumbing');
    expect(_typed(tester), 'Plumbing');
    final selection = tester.widget<TextField>(find.byType(TextField)).controller!.selection;
    expect(selection, const TextSelection.collapsed(offset: 8));
    expect(store.texts, ['Plumbing', 'electrician']);
  });

  testWidgets('the keyboard\'s search key searches the text; a blank one does nothing', (
    tester,
  ) async {
    final store = await _openSearch(tester, _api());

    await tester.enterText(find.byType(TextField), '   ');
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();
    expect(find.byType(ResultsScreen), findsNothing);
    expect(store.writes, isEmpty);

    await tester.enterText(find.byType(TextField), '  geyser   repair ');
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();

    await leaveResultsFor(tester, 'geyser   repair');
    expect(_typed(tester), 'geyser   repair');
    // Spaces collapse as the server keeps a search.
    expect(store.texts, ['geyser repair']);
  });

  testWidgets('typing past hides the older suggestions and cancels their ask (CS-42)', (
    tester,
  ) async {
    final held = Completer<Object?>();
    final adapter = FakeHttpAdapter(
      respond: (request) => request.queryParameters['q'] == 'plu' ? held.future : _plumbing,
    );
    await _openSearch(tester, adapter);
    await _type(tester, 'pl');
    expect(find.text('Plumbing'), findsOneWidget);

    await tester.enterText(find.byType(TextField), 'plu');
    await tester.pump();
    expect(find.text('Plumbing'), findsNothing);
    await tester.pump(suggestionDelay);
    await _type(tester, 'plum');

    expect(_asks(adapter)[1].cancelToken!.isCancelled, isTrue);
    held.complete(_plumbing);
  });

  testWidgets('the clear button empties the box, and the recent searches show again', (
    tester,
  ) async {
    await _openSearch(tester, _api(), recents: ['electrician']);
    await _type(tester, 'pl');

    await tester.tap(find.byTooltip('Clear search text'));
    await tester.pumpAndSettle();

    expect(_typed(tester), isEmpty);
    expect(find.byTooltip('Clear search text'), findsNothing);
    expect(_shown(tester), ['Recent searches', 'electrician']);
  });

  testWidgets('suggestions that fail are hidden silently; the search still works (SCR-MC-04)', (
    tester,
  ) async {
    await _openSearch(tester, _api(problem(503, 'unavailable')));

    await _type(tester, 'pl');
    expect(_shown(tester), isEmpty);
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();

    expect(find.text('Results for “pl”'), findsOneWidget);
  });

  testWidgets('leaving the screen cancels an ask still waiting for its answer (CS-42)', (
    tester,
  ) async {
    final held = Completer<Object?>();
    final adapter = FakeHttpAdapter(
      respond: (request) => request.path == _path ? held.future : null,
    );
    await _openSearch(tester, adapter);
    await tester.enterText(find.byType(TextField), 'pl');
    await tester.pump(suggestionDelay);

    await tester.pageBack();
    await tester.pumpAndSettle();

    expect(find.byType(SearchScreen), findsNothing);
    expect(_asks(adapter).single.cancelToken!.isCancelled, isTrue);
    held.complete(_plumbing);
  });

  testWidgets('a signed-in user\'s ask carries their token; their recents are the account\'s '
      '(API-20.2, API-30.7)', (tester) async {
    DateTime now() => tester.binding.clock.now();
    final api = FakeIdentityApi(now);
    api.answers[_path] = (_) => {
      'suggestions': [
        _suggestion('plumber near me', 'RECENT'),
        _suggestion('Plumbing', 'CATEGORY'),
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
    expect(_shown(tester), ['Recent searches', 'plumber near me']);

    await _type(tester, 'plu');

    expect(api.requestsTo(_path).single.headers['Authorization'], 'Bearer access-for-refresh-1');
    expect(_shown(tester), ['Recent searches', 'plumber near me', 'Categories', 'Plumbing']);

    await tester.tap(find.text('Plumbing'));
    await tester.pumpAndSettle();
    // The server records a signed-in user's search when Results asks for it (ST-035).
    expect(store.writes, isEmpty);
  });

  testWidgets('speaks Kannada: asks in Kannada and shows Kannada in a Kannada font (NFR-11)', (
    tester,
  ) async {
    final adapter = _api({
      'suggestions': [_suggestion('ನಲ್ಲಿ ರಿಪೇರಿ', 'CATEGORY', locale: 'kn')],
      'didYouMean': _suggestion('ನಲ್ಲಿ', 'CATEGORY', locale: 'kn'),
    });
    await _openSearch(tester, adapter, locale: const Locale('kn'));
    expect(find.widgetWithText(TextField, 'ಉತ್ಪನ್ನ, ಸೇವೆ ಅಥವಾ ಅಂಗಡಿಯನ್ನು ಹುಡುಕಿ'), findsOneWidget);

    await _type(tester, 'ನಲಿ');

    expect(_asks(adapter).single.queryParameters, {'q': 'ನಲಿ', 'lang': 'kn'});
    expect(_shown(tester), ['ನೀವು ಹುಡುಕಿದ್ದು ನಲ್ಲಿ ಆಗಿತ್ತೇ?', 'ವರ್ಗಗಳು', 'ನಲ್ಲಿ ರಿಪೇರಿ']);
    expect(tester.widget<Text>(find.text('ನಲ್ಲಿ ರಿಪೇರಿ')).locale, const Locale('kn'));
  });
}
