import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/customer/category_list_screen.dart';
import 'package:itsnearby/features/customer/search/search_screen.dart';
import 'package:itsnearby/features/customer/search/suggestion_list.dart';
import 'package:material_ui/material_ui.dart';

import '../support/recent_searches.dart';
import '../support/search_input.dart';
import '../support/test_app.dart';

// SCR-MC-04 before anything is typed: the box, the recent searches (ENG-02) and the categories.

void main() {
  testWidgets('the home\'s search box opens the search screen, ready to type (SCR-MC-04)', (
    tester,
  ) async {
    await openSearch(tester, suggestionsApi());

    expect(find.byType(SearchScreen), findsOneWidget);
    final field = tester.widget<TextField>(find.byType(TextField));
    expect(field.autofocus, isTrue);
    expect(field.textInputAction, TextInputAction.search);
    expect(find.widgetWithText(TextField, searchHint), findsOneWidget);
    expect(find.byTooltip('Clear search text'), findsNothing);
  });

  testWidgets('a screen reader hears the home\'s search box as a button that opens the screen', (
    tester,
  ) async {
    // Disposed on every path, before the end-of-test check (a tear-down would run after it).
    final semantics = tester.ensureSemantics();
    try {
      final container = testContainer(
        suggestionsApi(),
        recentSearchStore: FakeRecentSearchStore.holding([]),
      );
      addTearDown(container.dispose);
      await pumpApp(tester, container);

      expect(
        tester.getSemantics(find.bySemanticsLabel(searchBoxName)),
        isSemantics(label: searchBoxName, isButton: true, hasTapAction: true, isTextField: false),
      );
      tester.semantics.tap(find.semantics.byLabel(searchBoxName));
      await tester.pumpAndSettle();

      expect(find.byType(SearchScreen), findsOneWidget);
    } finally {
      semantics.dispose();
    }
  });

  testWidgets('while the box is empty, a guest\'s newest 5 recent searches show (ENG-02)', (
    tester,
  ) async {
    await openSearch(
      tester,
      suggestionsApi(),
      recents: ['one', 'two', 'three', 'four', 'five', 'six'],
    );

    expect(shownRecents(tester), ['one', 'two', 'three', 'four', 'five']);
    expect(find.byType(SuggestionList), findsNothing);
  });

  testWidgets('with nothing searched before it is not empty: the categories are there (UX-54)', (
    tester,
  ) async {
    final adapter = FakeHttpAdapter(
      respond: (request) => request.path == '/v1/category-clusters'
          ? {
              'items': [
                {'code': 'HOME_SERVICES', 'name': 'Home services', 'isRestricted': false},
              ],
            }
          : null,
    );
    await openSearch(tester, adapter);
    expect(shownRecents(tester), isEmpty);
    expect(find.text('Browse categories'), findsOneWidget);

    await tester.tap(find.text('Home services'));
    await tester.pumpAndSettle();

    expect(find.byType(CategoryListScreen), findsOneWidget);
  });

  testWidgets('the box stands beside Back, and grows with the letters (WCAG 1.4.4)', (
    tester,
  ) async {
    tester.view.physicalSize = const Size(360, 800);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
    await openSearch(tester, suggestionsApi());
    Rect box() => tester.getRect(find.byType(TextField));
    final usual = box();
    final back = tester.getRect(find.byType(BackButton));
    expect(back.right, lessThanOrEqualTo(usual.left));
    expect(back.height, greaterThanOrEqualTo(48));
    expect(usual.right, 360 - 16);

    tester.platformDispatcher.textScaleFactorTestValue = 2;
    await tester.pumpAndSettle();
    expect(box().height, greaterThan(usual.height));
    // All of the hint, over as many lines as it needs (BUG-060).
    expect(tester.widget<TextField>(find.byType(TextField)).decoration!.hintMaxLines, 3);
  });

  testWidgets('choosing a recent search searches it again, moving it to the top', (tester) async {
    final store = await openSearch(tester, suggestionsApi(), recents: ['plumber', 'electrician']);

    await tester.tap(find.text('electrician'));
    await tester.pumpAndSettle();

    await leaveResultsFor(tester, 'electrician');
    expect(typedSearch(tester), 'electrician');
    expect(store.texts, ['electrician', 'plumber']);
  });
}
