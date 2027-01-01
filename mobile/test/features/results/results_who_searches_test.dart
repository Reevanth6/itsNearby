import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/session.dart';
import 'package:itsnearby/features/account/sign_in_sheet.dart';
import 'package:itsnearby/features/customer/results/results_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/location_app.dart';
import '../../support/test_app.dart';
import 'results_test_app.dart';

// SCR-MC-05 on Android (ST-036 slice 1): where a search starts from, and who it searches as.

void main() {
  group('the origin (LOC-01.9, DEC-016)', () {
    testWidgets('the approximate area is sent as its rounded point (LOC-01.7)', (tester) async {
      final app = await ResultsApp.open(
        tester,
        hasArea: false,
        approximate: richmondTownByIp,
        answer: (_) => resultsPage([resultCard(1)]),
      );
      await app.search('bulb');

      final asked = app.searches.single.queryParameters;
      expect([asked['lat'], asked['lon']], ['12.963', '77.6']);
      expect(asked.containsKey('localityId'), isFalse);
    });

    testWidgets('a search waits for the approximate area while it is still being looked up', (
      tester,
    ) async {
      final lookup = Completer<Object?>();
      final app = await ResultsApp.open(
        tester,
        hasArea: false,
        approximate: lookup.future,
        answer: (_) => resultsPage([resultCard(1)]),
      );
      await app.search('bulb');
      expect(app.searches, isEmpty);

      lookup.complete(richmondTownByIp);
      await app.settle();
      final asked = app.searches.single.queryParameters;
      expect([asked['lat'], asked['lon']], ['12.963', '77.6']);
      expect(cardTitles(tester), ['Bulb 1']);
    });

    testWidgets('with nothing known a typed search goes without an origin; if the API needs one, '
        'an area is asked for and then searched from', (tester) async {
      final app = await ResultsApp.open(
        tester,
        hasArea: false,
        answer: (request) => request.queryParameters['lat'] == null
            ? problem(400, 'validation_failed')
            : resultsPage([resultCard(1)]),
      );
      await app.search('bulb');

      expect(app.searches.single.queryParameters.containsKey('lat'), isFalse);
      expect(find.text('Choose your area to see results.'), findsOneWidget);
      await tester.tap(find.widgetWithText(FilledButton, 'Choose your area'));
      await tester.pumpAndSettle();
      await chooseInPicker(tester, app, 'Vinayaka Layout');

      expect(find.byType(ResultsScreen), findsOneWidget);
      expect(app.searches.last.queryParameters, containsPair('lat', '12.95'));
      expect(cardTitles(tester), ['Bulb 1']);
    });

    testWidgets('an area chosen from the results searches again from there', (tester) async {
      final app = await ResultsApp.open(tester, answer: (_) => resultsPage([resultCard(1)]));
      await app.search('bulb');

      await tester.tap(find.text('Change area'));
      await tester.pumpAndSettle();
      await chooseInPicker(tester, app, 'Vinayaka Layout');

      expect(find.byType(ResultsScreen), findsOneWidget);
      expect(app.searches, hasLength(2));
      expect(app.searches.last.queryParameters, containsPair('lon', '77.7'));

      // The same area again changes nothing.
      await tester.tap(find.text('Change area'));
      await tester.pumpAndSettle();
      await chooseInPicker(tester, app, 'Vinayaka Layout');
      expect(app.searches, hasLength(2));
    });
  });

  group('who searches (ENG-02, SRCH-X4, design §4, §6)', () {
    testWidgets("a signed-in user's search carries their token", (tester) async {
      final app = await ResultsApp.open(
        tester,
        signedInAs: 'refresh-0',
        answer: (_) => resultsPage([resultCard(1)]),
      );
      await app.search('bulb');

      expect(app.searches.single.headers['Authorization'], startsWith('Bearer access-for-'));
    });

    testWidgets(
      'a token the API answers as a guest\'s is refreshed once and the search asked again',
      (tester) async {
        var asked = 0;
        final app = await ResultsApp.open(
          tester,
          signedInAs: 'refresh-0',
          answer: (_) =>
              ++asked == 1 ? problem(401, 'sign_in_required') : resultsPage([resultCard(1)]),
        );
        await app.search('bulb');

        expect(app.searches, hasLength(2));
        expect(
          app.searches.last.headers['Authorization'],
          isNot(app.searches.first.headers['Authorization']),
        );
        expect(cardTitles(tester), ['Bulb 1']);
      },
    );

    testWidgets('a refresh the API refuses ends the session, and the search runs as a guest\'s', (
      tester,
    ) async {
      final app = await ResultsApp.open(
        tester,
        signedInAs: 'refresh-0',
        answer: (request) => request.headers.containsKey('Authorization')
            ? problem(401, 'sign_in_required')
            : resultsPage([resultCard(1)]),
      );
      app.identity.answers['/v1/auth/token/refresh'] = (_) => problem(401, 'invalid_token');
      await app.search('bulb');

      expect(app.container.read(sessionProvider), isA<GuestSession>());
      expect(cardTitles(tester), ['Bulb 1']);
      expect(app.searches.last.headers.containsKey('Authorization'), isFalse);
    });

    testWidgets('a token that can\'t be had is an error, never a guest\'s search', (tester) async {
      final app = await ResultsApp.open(
        tester,
        signedInAs: 'refresh-0',
        answer: (_) => problem(401, 'sign_in_required'),
      );
      // The token's refresh fails for a reason that may pass: the session stays.
      app.identity.answers['/v1/auth/token/refresh'] = (_) => problem(502, 'bad_gateway');
      await app.search('bulb');
      expect(tester.takeException(), isNotNull);

      expect(find.text("We couldn't load the results."), findsOneWidget);
      expect(app.searches, hasLength(1));
      expect(app.container.read(sessionProvider), isA<SignedInSession>());
    });

    testWidgets('a guest at 200 signs in and the list goes on from where it was (SCR-MC-05)', (
      tester,
    ) async {
      final app = await ResultsApp.open(
        tester,
        answer: (request) => switch (request.queryParameters['cursor']) {
          null => resultsPage(resultCards(1, 20), next: 'page-11'),
          _ when !request.headers.containsKey('Authorization') => problem(401, 'sign_in_required'),
          _ => resultsPage(resultCards(201, 202), radiusKm: 50),
        },
      );
      await app.search('bulb');
      await scrollResultsTo(tester, find.text('Sign in to see more results'), 500);

      await tester.tap(find.text('Sign in to see more results'));
      await tester.pumpAndSettle();
      expect(find.byType(SignInSheet), findsOneWidget);
      expect(
        find.descendant(
          of: find.byType(SignInSheet),
          matching: find.text('Sign in to see more results'),
        ),
        findsOneWidget,
      );
      await app.signInFromSheet();

      expect(app.searches.last.queryParameters['cursor'], 'page-11');
      expect(app.searches.last.headers['Authorization'], startsWith('Bearer '));
      await scrollResultsTo(tester, find.text('Bulb 202'), 300);
      expect(cardTitles(tester), containsAllInOrder(['Bulb 20', 'Bulb 201', 'Bulb 202']));
    });

    testWidgets('leaving sign-in without signing in keeps the guest\'s list', (tester) async {
      final app = await ResultsApp.open(
        tester,
        answer: (request) => request.queryParameters['cursor'] == null
            ? resultsPage(resultCards(1, 3), next: 'page-11')
            : problem(401, 'sign_in_required'),
      );
      await app.search('bulb');
      await scrollResultsTo(tester, find.text('Sign in to see more results'), 300);
      await tester.ensureVisible(find.text('Sign in to see more results'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Sign in to see more results'));
      await tester.pumpAndSettle();

      await tester.pageBack();
      await tester.pumpAndSettle();

      expect(cardTitles(tester), ['Bulb 1', 'Bulb 2', 'Bulb 3']);
      expect(find.text('Sign in to see more results'), findsOneWidget);
    });

    testWidgets('signing out while a search runs drops its answer and searches as a guest', (
      tester,
    ) async {
      final held = Completer<Object?>();
      final app = await ResultsApp.open(
        tester,
        signedInAs: 'refresh-0',
        answer: (request) => request.headers.containsKey('Authorization')
            ? held.future
            : resultsPage([resultCard(2)]),
      );
      await app.search('bulb');

      final signingOut = app.container.read(sessionProvider.notifier).signOut();
      await tester.pumpAndSettle();
      await signingOut;
      await tester.pumpAndSettle();
      held.complete(resultsPage([resultCard(1)]));
      await tester.pumpAndSettle();

      expect(cardTitles(tester), ['Bulb 2']);
    });

    testWidgets('until the stored session is known the results wait, then search', (tester) async {
      final held = Completer<void>();
      final app = await ResultsApp.open(
        tester,
        sessionStore: HeldSessionStore(held),
        answer: (_) => resultsPage([resultCard(1)]),
      );
      await app.search('bulb');

      expect(app.searches, isEmpty);
      expect(find.bySemanticsLabel('Searching…'), findsOneWidget);
      held.complete();
      await tester.pumpAndSettle();
      expect(cardTitles(tester), ['Bulb 1']);
    });
  });
}
