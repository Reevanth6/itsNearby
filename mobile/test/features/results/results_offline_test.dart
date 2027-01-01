import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:intl/intl.dart';
import 'package:itsnearby/core/look/state_label.dart';
import 'package:itsnearby/core/session.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/identity_api.dart';
import '../../support/last_results.dart';
import '../../support/location_app.dart';
import '../../support/test_app.dart';
import 'results_test_app.dart';

// SCR-MC-05 "last results cache for that exact query" (OD-13; ST-036 slice 3a, design §12): with
// no connection, a search's first page kept from earlier, under a banner.

Never _offline(RequestOptions request) =>
    throw DioException.connectionError(requestOptions: request, reason: 'offline');

String _banner(DateTime keptAt, {String locale = 'en'}) =>
    "You're offline. Showing results from ${DateFormat.jm(locale).format(keptAt.toLocal())}.";

void main() {
  group('offline, a search answered earlier (OD-13)', () {
    testWidgets('shows its first page under the banner with Try again; no paging, no end line', (
      tester,
    ) async {
      useTallScreen(tester);
      var isOnline = true;
      final store = FakeLastResultsStore();
      final app = await ResultsApp.open(
        tester,
        lastResultsStore: store,
        answer: (request) => switch ((isOnline, request.uri.queryParameters['cursor'])) {
          (false, _) => _offline(request),
          (true, null) => resultsPage(
            [
              resultCard(1, changes: {'openNow': true}),
              ...resultCards(2, 3),
            ],
            next: 'c2',
            notices: ['THIRD_PARTY_UNAVAILABLE'],
          ),
          (true, _) => resultsPage(resultCards(4, 5)),
        },
      );
      await app.search('bulb');
      expect(find.widgetWithText(StateLabel, 'Open now'), findsOneWidget);
      await leaveResultsFor(tester, 'bulb');

      isOnline = false;
      final askedOnline = app.searches.length;
      await app.search('bulb');

      expect(cardTitles(tester), ['Bulb 1', 'Bulb 2', 'Bulb 3']);
      expect(find.text(_banner(locationNow)), findsOneWidget);
      // Nobody can say so now.
      expect(find.widgetWithText(StateLabel, 'Open now'), findsNothing);
      expect(
        tester.getSemantics(find.text(_banner(locationNow))),
        matchesSemantics(label: _banner(locationNow), isLiveRegion: true),
      );
      expect(find.text('Some nearby businesses may be missing.'), findsOneWidget);
      // To the very end, where the end line would be.
      await tester.drag(find.byType(ListView).last, const Offset(0, -2000));
      await tester.pumpAndSettle();
      expect(find.text('Show more results'), findsNothing);
      expect(find.text("We couldn't load the results."), findsNothing);
      expect(find.textContaining('That is everything'), findsNothing);
      expect(find.textContaining('Widen'), findsNothing);
      final askedOffline = app.searches.skip(askedOnline);
      expect([for (final search in askedOffline) search.uri.queryParameters['cursor']], [null]);

      isOnline = true;
      await tester.drag(find.byType(ListView).last, const Offset(0, 600));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Try again'));
      await app.settle();
      expect(find.text(_banner(locationNow)), findsNothing);
      // On a window tall enough to build them all: in order, none twice.
      tester.view.physicalSize = const Size(800, 2400) * tester.view.devicePixelRatio;
      addTearDown(tester.view.reset);
      await tester.pumpAndSettle();
      expect(cardTitles(tester), ['Bulb 1', 'Bulb 2', 'Bulb 3', 'Bulb 4', 'Bulb 5']);
    });

    testWidgets('kept yesterday says so, in Kannada too', (tester) async {
      var now = locationNow;
      var isOnline = true;
      final app = await ResultsApp.open(
        tester,
        locale: const Locale('kn'),
        clock: () => now,
        answer: (request) => isOnline ? resultsPage(resultCards(1, 1)) : _offline(request),
      );
      final keptAt = locationNow;
      await app.search('bulb');
      // A Kannada back button's tooltip isn't "Back", which pageBack looks for.
      await tester.binding.handlePopRoute();
      await tester.pumpAndSettle();

      isOnline = false;
      now = DateTime(keptAt.toLocal().year, keptAt.toLocal().month, keptAt.toLocal().day + 1, 1);
      await app.search('bulb');

      final time = DateFormat.jm('kn').format(keptAt.toLocal());
      expect(
        find.text('ನೀವು ಆಫ್‌ಲೈನ್‌ನಲ್ಲಿದ್ದೀರಿ. ನಿನ್ನೆ $time ರ ಫಲಿತಾಂಶಗಳನ್ನು ತೋರಿಸಲಾಗುತ್ತಿದೆ.'),
        findsOneWidget,
      );
      expect(find.text('ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ'), findsOneWidget);
    });

    testWidgets('kept today says the time, in Kannada', (tester) async {
      var isOnline = true;
      final app = await ResultsApp.open(
        tester,
        locale: const Locale('kn'),
        answer: (request) => isOnline ? resultsPage(resultCards(1, 1)) : _offline(request),
      );
      await app.search('bulb');
      // A Kannada back button's tooltip isn't "Back", which pageBack looks for.
      await tester.binding.handlePopRoute();
      await tester.pumpAndSettle();

      isOnline = false;
      await app.search('bulb');

      final time = DateFormat.jm('kn').format(locationNow.toLocal());
      expect(
        find.text('ನೀವು ಆಫ್‌ಲೈನ್‌ನಲ್ಲಿದ್ದೀರಿ. $time ರ ಫಲಿತಾಂಶಗಳನ್ನು ತೋರಿಸಲಾಗುತ್ತಿದೆ.'),
        findsOneWidget,
      );
    });

    testWidgets('another search, or one kept over 24 hours ago, is the offline state', (
      tester,
    ) async {
      var now = locationNow;
      var isOnline = true;
      final app = await ResultsApp.open(
        tester,
        clock: () => now,
        answer: (request) => isOnline ? resultsPage(resultCards(1, 1)) : _offline(request),
      );
      await app.search('bulb');
      await leaveResultsFor(tester, 'bulb');
      isOnline = false;

      await app.search('bulbs');
      expect(find.text("You're offline. Check your connection and try again."), findsOneWidget);
      await leaveResultsFor(tester, 'bulbs');

      now = locationNow.add(const Duration(hours: 24));
      await app.search('bulb');
      expect(find.text("You're offline. Check your connection and try again."), findsOneWidget);
      expect(cardTitles(tester), isEmpty);
    });
  });

  group('what is kept', () {
    testWidgets('only a first page with cards: not an empty one, nor a next page', (tester) async {
      final store = FakeLastResultsStore();
      final app = await ResultsApp.open(
        tester,
        lastResultsStore: store,
        answer: (request) => switch (request.uri.queryParameters) {
          {'q': 'fan'} => emptySearchAnswer,
          {'cursor': 'c2'} => resultsPage(resultCards(21, 22)),
          _ => resultsPage(resultCards(1, 20), next: 'c2'),
        },
      );
      await app.search('fan');
      expect(store.writes, isEmpty);
      await leaveResultsFor(tester, 'fan');

      await app.search('bulb');
      await scrollResultsTo(tester, find.text('Bulb 22'), 300);

      expect(store.writes, hasLength(1));
      expect(store.searches.single.answer['results'], hasLength(20));
    });

    testWidgets('an offline next page keeps the cards and shows no kept page', (tester) async {
      final store = FakeLastResultsStore();
      final app = await ResultsApp.open(
        tester,
        lastResultsStore: store,
        answer: (request) => request.uri.queryParameters['cursor'] == null
            ? resultsPage(resultCards(1, 20), next: 'c2')
            : _offline(request),
      );
      await app.search('bulb');
      await scrollResultsTo(
        tester,
        find.text("You're offline. Check your connection and try again."),
        300,
      );

      expect(find.textContaining("Showing results from"), findsNothing);
      expect(cardTitles(tester), contains('Bulb 20'));
    });

    testWidgets("a signed-in user's go when they sign out: offline, the guest sees none", (
      tester,
    ) async {
      var isOnline = true;
      final store = FakeLastResultsStore();
      final app = await ResultsApp.open(
        tester,
        signedInAs: 'refresh-0',
        lastResultsStore: store,
        answer: (request) => isOnline ? resultsPage(resultCards(1, 1)) : _offline(request),
      );
      await app.search('bulb');
      expect(store.searches.single.isAccounts, isTrue);
      await leaveResultsFor(tester, 'bulb');

      final signingOut = app.container.read(sessionProvider.notifier).signOut();
      await tester.pumpAndSettle();
      await signingOut;
      isOnline = false;
      await app.search('bulb');

      expect(find.text("You're offline. Check your connection and try again."), findsOneWidget);
      expect(store.searches, isEmpty);
    });

    testWidgets("a guest's are not shown to a signed-in user", (tester) async {
      var isOnline = true;
      final app = await ResultsApp.open(
        tester,
        answer: (request) => isOnline ? resultsPage(resultCards(1, 1)) : _offline(request),
      );
      await app.search('bulb');
      await leaveResultsFor(tester, 'bulb');

      final signingIn = app.container
          .read(sessionProvider.notifier)
          .signInWithCode('challenge-1', '123456');
      await tester.pumpAndSettle();
      await signingIn;
      isOnline = false;
      await app.search('bulb');

      expect(find.text("You're offline. Check your connection and try again."), findsOneWidget);
    });
  });
}
