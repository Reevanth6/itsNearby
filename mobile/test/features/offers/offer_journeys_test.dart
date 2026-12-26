import 'package:flutter/services.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/isolated.dart';
import 'package:itsnearby/core/profile/share_text.dart';
import 'package:itsnearby/features/customer/offers/offer_screen.dart';
import 'package:itsnearby/features/customer/profile/branch_profile_screen.dart';
import 'package:itsnearby/features/customer/results/results_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/branch_profile.dart';
import '../../support/offers.dart';
import '../../support/offers_app.dart';
import '../../support/test_app.dart';
import '../results/results_test_app.dart';

// From a search to an offer and back, and what a customer does on its page: report it and share it
// (ST-066 design §5, ST-071 design §1).

const _reports = '/v1/reports';
const _origin = 'https://example.test';
const _shareChannel = MethodChannel('dev.fluttercommunity.plus/share');
final _seller = offerDetailAnswer()['branch']! as Map<String, Object?>;

double _listOffset(WidgetTester tester) =>
    tester.widget<ListView>(find.byType(ListView).last).controller!.offset;

void main() {
  testWidgets('a search card opens its offer, and Back comes to the same place in the results '
      '(DEC-073 item 1, AC-17)', (tester) async {
    final app = await ResultsApp.open(tester, answer: (_) => resultsPage(resultCards(1, 20)));
    app.identity.answers.addAll({
      '/v1/offers/offer-12': (_) => offerDetailAnswer(
        changes: {
          'title': 'Bulb 12',
          'branch': {..._seller, 'id': 'branch-12'},
        },
      ),
      '/v1/branches/branch-12': (_) => branchAnswer(changes: {'id': 'branch-12'}),
      OffersApp.categoryPath: (_) => categoryAnswer(),
    });
    await app.search('bulb');
    await scrollResultsTo(tester, find.text('Bulb 12'), 300);
    await tester.ensureVisible(find.text('Bulb 12'));
    await tester.pumpAndSettle();
    final offset = _listOffset(tester);
    expect(offset, greaterThan(0));

    await tester.tap(find.text('Bulb 12'));
    await app.settle();
    expect(find.byType(OfferScreen), findsOneWidget);
    expect(find.text('Sold by'), findsOneWidget);

    await tester.pageBack();
    await tester.pumpAndSettle();
    expect(find.byType(ResultsScreen), findsOneWidget);
    expect(_listOffset(tester), offset);
    expect(find.text('Bulb 12').hitTestable(), findsOneWidget);
    expect(app.searches, hasLength(1), reason: 'the results are not asked for again');
  });

  testWidgets('a card’s offer that has gone since the search says so (AC-18)', (tester) async {
    final app = await ResultsApp.open(tester, answer: (_) => resultsPage([resultCard(1)]));
    app.identity.answers.addAll({
      '/v1/offers/offer-1': (_) => const FakeResponse(404, {'code': 'not_found'}),
      '/v1/branches/branch-1': (_) => branchAnswer(changes: {'id': 'branch-1'}),
    });
    await app.search('bulb');

    await tester.tap(find.text('Bulb 1'));
    await app.settle();

    expect(find.text("This isn't listed now"), findsOneWidget);
    expect(find.text('See what ${isolated('Sri Ganesh Electricals')} offers'), findsOneWidget);
  });

  group('"Report wrong info" on an item', () {
    Future<OffersApp> openReport(
      WidgetTester tester, {
      Map<String, Object?> offer = const {},
      bool isShopAsked = true,
    }) async {
      FlutterSecureStorage.setMockInitialValues({});
      tester.view.physicalSize = const Size(800, 2400);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.reset);
      final app = await OffersApp.start(
        tester,
        answers: {
          OffersApp.offerPath: (_) => offerDetailAnswer(changes: offer),
          _reports: (_) => FakeResponse(202, {'isShopAsked': isShopAsked}),
        },
      );
      await app.openOffer();
      await tester.tap(find.text('Report wrong info'));
      await tester.pumpAndSettle();
      return app;
    }

    Future<void> tap(WidgetTester tester, String text) async {
      await tester.tap(find.text(text));
      await tester.pumpAndSettle();
    }

    testWidgets('names the item and its shop, and sends the price with the item’s id', (
      tester,
    ) async {
      final app = await openReport(tester);
      expect(
        find.text(
          '${isolated('Samsung 25W Super Fast Charger')}, ${isolated('Sri Ganesh Electricals')}',
        ),
        findsOneWidget,
      );
      // An item's reasons, none of the shop's.
      for (final reason in [
        'The price',
        'It isn’t sold here',
        'This may be a fraud',
        'Something else',
      ]) {
        expect(find.text(reason), findsOneWidget);
      }
      expect(find.text('The phone number'), findsNothing);

      await tap(tester, 'The price');
      await tester.enterText(find.byType(TextField), 'They asked for ₹1,650');
      await tap(tester, 'Send report');

      expect(app.api.requestsTo(_reports).single.data, {
        'branchId': branchId,
        'offerId': offerId,
        'reason': 'WRONG_PRICE',
        'details': 'They asked for ₹1,650',
      });
      expect(find.text('We asked the shop to check the price.'), findsOneWidget);
      await tap(tester, 'Back to Samsung 25W Super Fast Charger');
      expect(find.byType(OfferScreen), findsOneWidget);
    });

    testWidgets('a service isn’t "sold": the words say they don’t offer it', (tester) async {
      final app = await openReport(
        tester,
        offer: {
          'serviceDetails': {'confirmedAt': null, 'freshness': 'STALE'},
        },
      );

      await tap(tester, 'They don’t offer this');
      expect(find.text('Anything that helps us? (optional)'), findsOneWidget);
      await tap(tester, 'Send report');

      expect(app.api.requestsTo(_reports).single.data, containsPair('reason', 'WRONG_STOCK'));
      expect(find.text('We asked the shop if it still offers this.'), findsOneWidget);
    });

    testWidgets('of a fraud the shop isn’t told, whatever the API says', (tester) async {
      await openReport(tester);

      await tap(tester, 'This may be a fraud');
      expect(find.text('Only our team reads this. The shop isn’t told.'), findsOneWidget);
      await tester.enterText(find.byType(TextField), 'They took money and never came.');
      await tap(tester, 'Send report');

      expect(find.text('Our team looks at it.'), findsOneWidget);
      expect(find.textContaining('We asked the shop'), findsNothing);
    });

    testWidgets('the field is read out by its question and its hint', (tester) async {
      final semantics = tester.ensureSemantics();
      await openReport(tester);
      await tap(tester, 'The price');

      expect(
        find.bySemanticsLabel(
          RegExp(r'^What should it be\? \(optional\), Don’t give your own name or number\.'),
        ),
        findsOneWidget,
      );
      semantics.dispose();
    });
  });

  group('Share on an item', () {
    Future<List<String>> share(
      WidgetTester tester, {
      Map<String, Object?> offer = const {},
      Map<String, Object?> branch = const {},
    }) async {
      final shared = <String>[];
      final messenger = tester.binding.defaultBinaryMessenger;
      messenger.setMockMethodCallHandler(_shareChannel, (call) async {
        shared.add((call.arguments as Map<Object?, Object?>)['text']! as String);
        return 'dev.fluttercommunity.plus/share/unavailable';
      });
      addTearDown(() => messenger.setMockMethodCallHandler(_shareChannel, null));
      final app = await OffersApp.start(
        tester,
        overrides: [shareOriginProvider.overrideWithValue(_origin)],
        answers: {
          OffersApp.offerPath: (_) => offerDetailAnswer(changes: offer),
          OffersApp.branchPath: (_) => branchAnswer(changes: branch),
        },
      );
      await app.openOffer();
      final button = find.byTooltip('Share');
      if (button.evaluate().isNotEmpty) {
        await tester.tap(button);
        await tester.pumpAndSettle();
      }
      return shared;
    }

    const shopUrl = '$_origin/en/b/sri-ganesh-electricals-koramangala-$branchId';

    testWidgets('says its name, category and locality, and its own page', (tester) async {
      expect(await share(tester), [
        'Samsung 25W Super Fast Charger · Chargers and cables · Koramangala\n'
            '$shopUrl/o/samsung-25w-super-fast-charger-$offerId',
      ]);
    });

    testWidgets('without a slug its page is the id alone', (tester) async {
      final [text] = await share(tester, offer: {'slug': null});
      expect(text, endsWith('$shopUrl/o/$offerId'));
    });

    testWidgets('a service area’s has no address, even if the API sent one (AC-19, LOC-05)', (
      tester,
    ) async {
      final [text] = await share(
        tester,
        branch: {
          ...serviceAreaChanges,
          'publicLocation': {'lat': 12.935, 'lon': 77.624, 'addressText': '80 Feet Road'},
        },
      );
      expect(tester.takeException(), isFormatException, reason: 'the point is reported');
      expect(text, isNot(contains('80 Feet Road')));
      expect(text, isNot(contains('12.9')));
    });

    testWidgets('is hidden when the item’s slug isn’t one', (tester) async {
      expect(await share(tester, offer: {'slug': '../../evil'}), isEmpty);
      expect(find.byTooltip('Share'), findsNothing);
      expect(find.byType(BranchProfileScreen), findsNothing);
    });
  });
}
