import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/look/brand_bar.dart';
import 'package:itsnearby/features/customer/offers/branch_offers_screen.dart';
import 'package:itsnearby/features/customer/offers/offer_row.dart';
import 'package:itsnearby/features/customer/offers/offer_screen.dart';
import 'package:itsnearby/features/customer/offers/page_problem.dart';
import 'package:itsnearby/features/customer/profile/not_available_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/branch_profile.dart';
import '../../support/offers.dart';
import '../../support/offers_app.dart';
import '../../support/test_app.dart';

// What a business sells: up to ten on its page, and all of it in the list (ST-066 design §3 and
// §5).

List<Map<String, Object?>> _cards(int from, int to) => [
  for (var number = from; number <= to; number++) offerCard(number),
];

Future<void> _scrollTo(WidgetTester tester, Finder target) =>
    tester.scrollUntilVisible(target, 300, scrollable: find.byType(Scrollable).last);

void main() {
  group('on its page', () {
    Future<OffersApp> openShop(WidgetTester tester, Map<String, Object?> branch) async {
      final app = await OffersApp.start(
        tester,
        answers: {OffersApp.branchPath: (_) => branchAnswer(changes: branch)},
      );
      await app.openShop();
      return app;
    }

    testWidgets('three are shown, with no "See all" (AC-1)', (tester) async {
      await openShop(tester, {'offersPreview': _cards(1, 3)});

      expect(find.text('Products and services'), findsOneWidget);
      await _scrollTo(tester, find.text('Offer 3'));
      await _scrollTo(tester, find.text('Opening hours'));
      expect(find.text('See all'), findsNothing);
    });

    testWidgets('with ten, "See all" leads to the list; TalkBack hears whose (AC-1)', (
      tester,
    ) async {
      final app = await openShop(tester, {'offersPreview': _cards(1, 10)});

      await _scrollTo(tester, find.text('See all'));
      expect(
        find.bySemanticsLabel('See all products and services from Sri Ganesh Electricals'),
        findsOneWidget,
      );
      await tester.ensureVisible(find.text('See all'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('See all'));
      await app.settle();
      expect(find.byType(BranchOffersScreen), findsOneWidget);
    });

    testWidgets('none says so', (tester) async {
      await openShop(tester, {'offersPreview': <Object>[]});
      expect(find.text('No products or services listed yet.'), findsOneWidget);
    });

    testWidgets('an answer that can’t be read says that, not "none"', (tester) async {
      await openShop(tester, {'offersPreview': null});
      expect(
        find.text("We couldn't load the products and services. Try again shortly."),
        findsOneWidget,
      );
    });

    testWidgets('a PG has rooms', (tester) async {
      await openShop(tester, {'isStay': true, 'offersPreview': _cards(1, 1)});
      expect(find.text('Rooms'), findsOneWidget);
    });

    testWidgets('closed for good, nothing is for sale (DEC-073 item 3)', (tester) async {
      await openShop(tester, {
        'operationalStatus': 'PERMANENTLY_CLOSED',
        'offersPreview': _cards(1, 1),
      });
      expect(find.text('Permanently closed'), findsOneWidget);
      expect(find.text('Products and services'), findsNothing);
      expect(find.text('Offer 1'), findsNothing);
    });

    testWidgets(
      'a row is one button to TalkBack, says how sure each fact is, and opens the offer',
      (tester) async {
        final semantics = tester.ensureSemantics();
        final app = await openShop(tester, {
          'offersPreview': [
            offerCard(
              1,
              title: 'Ceiling fan',
              changes: {
                'brand': 'Usha',
                'validUntil': '2027-03-31T18:29:59Z',
                'price': fixedPrice(300, changes: {'type': 'HOURLY', 'minHours': 2}),
              },
            ),
          ],
        });
        const spoken =
            'Ceiling fan, Usha, ₹300/hour, Confirmed 2 days ago, Minimum 2 hours, '
            'In stock · Confirmed 2 days ago, Listed until 31 Mar 2027';
        final row = find.bySemanticsLabel(spoken);
        await _scrollTo(tester, row);
        expect(tester.getSemantics(row), matchesSemantics(isButton: true, hasTapAction: true));

        tester.semantics.tap(find.semantics.byLabel(spoken));
        await app.settle();
        expect(find.byType(OfferScreen), findsOneWidget);
        semantics.dispose();
      },
    );

    testWidgets('offline, the page says so, which isn’t "couldn’t load" (S3-U7)', (tester) async {
      var isOnline = false;
      final app = await OffersApp.start(
        tester,
        answers: {
          OffersApp.branchPath: (request) => isOnline
              ? branchAnswer()
              : throw DioException.connectionError(requestOptions: request, reason: 'offline'),
        },
      );
      await app.openShop();
      expect(find.text("You're offline. Check your connection and try again."), findsOneWidget);

      isOnline = true;
      await tester.tap(find.text('Try again'));
      await app.settle();
      expect(find.text('Sri Ganesh Electricals'), findsOneWidget);
    });

    testWidgets('a rental’s row says whether it can be had, a room’s who can stay', (tester) async {
      await openShop(tester, {
        'offersPreview': [
          offerCard(
            1,
            changes: {
              'stock': null,
              'availability': {'state': 'UNAVAILABLE'},
              'stay': {'for': 'MEN'},
            },
          ),
        ],
      });

      await _scrollTo(tester, find.text('Men only'));
      expect(find.text('Not available for now'), findsOneWidget);
    });
  });

  group('the list', () {
    Future<OffersApp> openList(
      WidgetTester tester, {
      required FutureOr<Object?> Function(RequestOptions request) offers,
      Map<String, Object?> branch = const {},
    }) async {
      final app = await OffersApp.start(
        tester,
        answers: {
          OffersApp.offersPath: offers,
          OffersApp.branchPath: (_) => branchAnswer(changes: branch),
        },
      );
      await app.openList();
      return app;
    }

    testWidgets('asks for the next page as its end comes near, once, and shows none twice', (
      tester,
    ) async {
      final app = await openList(
        tester,
        offers: (request) => request.queryParameters['cursor'] == null
            ? {'items': _cards(1, 20), 'nextCursor': 'c2'}
            // Offer 20 was renamed between the two pages.
            : {'items': _cards(20, 25), 'nextCursor': null},
      );
      expect(find.widgetWithText(PageTitle, 'Products and services'), findsOneWidget);
      expect(find.text('Sri Ganesh Electricals'), findsOneWidget);
      List<Object?> cursors() => [
        for (final request in app.api.requestsTo(OffersApp.offersPath))
          request.queryParameters['cursor'],
      ];
      expect(cursors(), [null], reason: 'nothing more until it is scrolled');

      await _scrollTo(tester, find.text('Offer 25'));
      expect(cursors(), [null, 'c2']);
      expect(app.api.requestsTo(OffersApp.offersPath).last.queryParameters, {
        'lang': 'en',
        'limit': '20',
        'cursor': 'c2',
      });

      tester.view.physicalSize = const Size(800, 6000);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.reset);
      await tester.pumpAndSettle();
      expect(
        [for (final row in tester.widgetList<OfferRow>(find.byType(OfferRow))) row.offer.title],
        [for (var number = 1; number <= 25; number++) 'Offer $number'],
      );
      expect(find.text('Loading…'), findsNothing);
    });

    testWidgets('a page that fails keeps the offers shown, and Try again asks for it (AC-15)', (
      tester,
    ) async {
      var isDown = true;
      final app = await openList(
        tester,
        offers: (request) => request.queryParameters['cursor'] == null
            ? {'items': _cards(1, 20), 'nextCursor': 'c2'}
            : isDown
            ? const FakeResponse(400, {'code': 'x'})
            : {'items': _cards(21, 22), 'nextCursor': null},
      );

      await _scrollTo(tester, find.text("We couldn't load more."));
      expect(find.text('Offer 20'), findsOneWidget);
      expect(app.api.requestsTo(OffersApp.offersPath), hasLength(2), reason: 'not again by itself');

      isDown = false;
      await tester.ensureVisible(find.text('Try again'));
      await tester.pumpAndSettle();
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      await _scrollTo(tester, find.text('Offer 22'));
      expect(find.text("We couldn't load more."), findsNothing);
    });

    testWidgets('left while a page is on its way, it changes nothing (CS-41)', (tester) async {
      final held = Completer<Object?>();
      final app = await openList(
        tester,
        offers: (request) => request.queryParameters['cursor'] == null
            ? {'items': _cards(1, 20), 'nextCursor': 'c2'}
            : held.future,
      );
      await _scrollTo(tester, find.text('Loading…'));
      final request = app.api.requestsTo(OffersApp.offersPath).last;
      expect(request.queryParameters['cursor'], 'c2');

      await tester.pageBack();
      await app.settle();
      expect(request.cancelToken?.isCancelled, isTrue);
      held.complete({'items': _cards(21, 22), 'nextCursor': null});
      await app.settle();

      expect(tester.takeException(), isNull);
      expect(find.byType(BranchOffersScreen), findsNothing);
    });

    testWidgets('an empty one says so', (tester) async {
      await openList(tester, offers: (_) => {'items': <Object>[], 'nextCursor': null});
      expect(find.text('No products or services listed yet.'), findsOneWidget);
    });

    testWidgets('of a business closed for good it shows the banner alone', (tester) async {
      await openList(
        tester,
        offers: (_) => {'items': _cards(1, 2), 'nextCursor': null},
        branch: {'operationalStatus': 'PERMANENTLY_CLOSED', 'isStay': true},
      );
      expect(find.widgetWithText(PageTitle, 'Rooms'), findsOneWidget);
      expect(find.text('Permanently closed'), findsOneWidget);
      expect(find.byType(OfferRow), findsNothing);
      expect(find.text('No products or services listed yet.'), findsNothing);
    });

    testWidgets('that can’t be read says so, and Try again reads it (UX-ST-03)', (tester) async {
      var isDown = true;
      final app = await openList(
        tester,
        offers: (request) => isDown
            ? throw DioException.connectionError(requestOptions: request, reason: 'offline')
            : {'items': _cards(1, 2), 'nextCursor': null},
      );
      expect(find.byType(PageProblem), findsOneWidget);
      expect(find.text("You're offline. Check your connection and try again."), findsOneWidget);

      isDown = false;
      await tester.tap(find.text('Try again'));
      await app.settle();
      expect(find.text('Offer 2'), findsOneWidget);
    });

    testWidgets('of a shop that is gone says that, not to try again (S-12)', (tester) async {
      const gone = FakeResponse(404, {'code': 'not_found'});
      final app = await OffersApp.start(
        tester,
        answers: {OffersApp.offersPath: (_) => gone, OffersApp.branchPath: (_) => gone},
      );
      await app.openList();

      expect(find.text('This listing is no longer available'), findsOneWidget);
      expect(find.text('Try again'), findsNothing);
    });

    testWidgets('left for half an hour, it is read again from the top on return (INV-06)', (
      tester,
    ) async {
      var now = OffersApp.now;
      final app = await OffersApp.start(tester, clock: () => now);
      await app.openList();
      expect(app.api.requestsTo(OffersApp.offersPath), hasLength(1));

      now = now.add(const Duration(minutes: 30));
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      await app.settle();

      expect(app.api.requestsTo(OffersApp.offersPath), hasLength(2));
      expect(find.text('Offer 1'), findsOneWidget);
    });

    testWidgets('read by "Try again", it is current from then', (tester) async {
      var now = OffersApp.now;
      var isDown = true;
      final app = await OffersApp.start(
        tester,
        clock: () => now,
        answers: {
          OffersApp.offersPath: (_) => isDown
              ? const FakeResponse(400, {'code': 'x'})
              : {
                  'items': [offerCard(1)],
                  'nextCursor': null,
                },
        },
      );
      await app.openList();
      now = now.add(const Duration(minutes: 20));
      isDown = false;
      await tester.tap(find.text('Try again'));
      await app.settle();
      expect(app.api.requestsTo(OffersApp.offersPath), hasLength(2));

      now = now.add(const Duration(minutes: 20));
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      await app.settle();

      expect(app.api.requestsTo(OffersApp.offersPath), hasLength(2));
    });

    testWidgets('comes back after Android ended the app; a broken saved route asks for nothing', (
      tester,
    ) async {
      final app = await openList(
        tester,
        offers: (_) => {'items': _cards(1, 2), 'nextCursor': null},
      );
      await restartFromSavedState(tester, app.container);
      await app.settle();
      expect(find.text('Offer 2'), findsOneWidget);

      final before = app.api.adapter.requests.length;
      final navigator = tester.state<NavigatorState>(find.byType(Navigator).first);
      for (final arguments in [null, '', 7]) {
        navigator.restorablePush(BranchOffersScreen.route, arguments: arguments);
        await tester.pumpAndSettle();
        expect(find.byType(NotAvailableScreen), findsOneWidget);
        await tester.pageBack();
        await tester.pumpAndSettle();
      }
      expect(app.api.adapter.requests, hasLength(before));
    });
  });
}
