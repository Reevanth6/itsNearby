import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/look/brand_bar.dart';
import 'package:itsnearby/core/look/state_label.dart';
import 'package:itsnearby/features/account/sign_in_sheet.dart';
import 'package:itsnearby/features/customer/offers/offer_screen.dart';
import 'package:itsnearby/features/customer/profile/branch_profile_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/branch_profile.dart';
import '../../support/offers.dart';
import '../../support/offers_app.dart';
import '../../support/test_app.dart';
import '../../support/url_launcher.dart';

// SCR-MC-08, an offer's page (ST-066 design §4 and §5): what it says of each kind of offer, and
// whose it is. When it can't be shown has its own file.

const _pm = ' PM';

Finder _label(String text) => find.widgetWithText(StateLabel, text);

void main() {
  testWidgets('a product: what it is, its price and stock each with its own confirmation, whose it '
      'is, and the rest (CAT-06)', (tester) async {
    final app = await openOfferPage(
      tester,
      offer: {
        'stock': {
          'status': 'LOW_STOCK',
          'confirmedAt': '2026-12-14T07:00:00Z',
          'freshness': 'FRESH',
        },
        'price': fixedPrice(
          1499,
          changes: {'mrp': 1999, 'confirmedAt': '2026-12-06T07:00:00Z', 'freshness': 'AGING'},
        ),
      },
    );

    expect(find.widgetWithText(PageTitle, 'Samsung 25W Super Fast Charger'), findsOneWidget);
    expect(find.text('Samsung · EP-TA800'), findsOneWidget);
    expect(find.text('Chargers and cables'), findsOneWidget);
    expect(find.text('₹1,499', findRichText: true), findsOneWidget);
    expect(find.text('Confirmed 9 days ago – may have changed · MRP ₹1,999'), findsOneWidget);
    expect(_label('Low stock · Confirmed 1 day ago'), findsOneWidget);
    expect(find.text('Listed until 31 Mar 2027'), findsOneWidget);
    expect(find.text('Sold by'), findsOneWidget);
    expect(find.text('Koramangala'), findsOneWidget);
    expect(_label('Verified business'), findsOneWidget);
    // BUG-101.
    expect(find.textContaining('We checked who runs it, not its trade licences'), findsOneWidget);
    expect(_label('Open now · Closes 6:00$_pm'), findsOneWidget);
    expect(find.text('Fast charger with a USB-C socket. Cable not included.'), findsOneWidget);
    for (final words in ['Socket', 'USB-C', 'Power', '25 W', 'Original', 'Yes']) {
      expect(find.text(words), findsOneWidget);
    }
    expect(find.text('Report wrong info'), findsOneWidget);
    // Read as a guest reads it: what it says is nobody's own (security ST-066).
    final request = app.api.requestsTo(OffersApp.offerPath).single;
    expect(request.headers['Authorization'], isNull);
    expect(request.queryParameters, {'lang': 'en'});
  });

  testWidgets('its shop’s name opens the shop, and Back comes back', (tester) async {
    await openOfferPage(tester);

    await tester.tap(find.widgetWithText(TextButton, 'Sri Ganesh Electricals'));
    await tester.pumpAndSettle();
    expect(find.byType(BranchProfileScreen), findsOneWidget);

    await tester.pageBack();
    await tester.pumpAndSettle();
    expect(find.byType(OfferScreen), findsOneWidget);
    expect(find.text('Sold by'), findsOneWidget);
  });

  testWidgets('a guest taps Call, signs in, and the dialer opens over the same page (AC-11)', (
    tester,
  ) async {
    final opened = mockUrlLauncher();
    final app = await openOfferPage(
      tester,
      answers: {
        OffersApp.branchPath: (request) => branchAnswer(
          changes: request.headers['Authorization'] == null ? const {} : signedInChanges,
        ),
      },
    );
    app.api.missingConsents = const [];

    await tester.tap(find.text('Sign in to call'));
    await tester.pumpAndSettle();
    expect(find.byType(SignInSheet), findsOneWidget);
    await app.signIn();

    expect(opened, ['tel:+919845012345']);
    expect(find.byType(OfferScreen), findsOneWidget);
    expect(find.text('Call +91 98450 12345'), findsOneWidget);
  });

  testWidgets("its shop's website stays on the shop's own page (ST-121 design §8)", (tester) async {
    await openOfferPage(tester, branch: {'hasWebsite': true});

    expect(find.text('Sign in to call'), findsOneWidget);
    expect(find.text('Website'), findsNothing);
  });

  testWidgets('a price on enquiry shows no figure, whatever the API sent (AC-4)', (tester) async {
    await openOfferPage(
      tester,
      offer: {
        'price': {'type': 'QUOTE', 'amount': 500, 'mrp': 900, 'freshness': 'FRESH'},
        'stock': null,
        'validUntil': null,
      },
    );

    expect(find.text('Price on enquiry', findRichText: true), findsOneWidget);
    expect(find.textContaining('₹', findRichText: true), findsNothing);
  });

  testWidgets('a business closed for good: the banner, no price, stock, terms or batches, and no '
      'Call (AC-13, DEC-073 item 3)', (tester) async {
    await openOfferPage(
      tester,
      branch: {'operationalStatus': 'PERMANENTLY_CLOSED'},
      offer: {
        'availability': {'state': 'AVAILABLE', 'confirmedAt': '2026-12-15T08:00:00Z'},
        'attributes': {'rental_deposit': '₹2,000'},
        'batches': [
          {
            'days': ['MON'],
            'startTime': '18:00',
            'endTime': '19:00',
          },
        ],
      },
    );

    expect(find.text('Permanently closed'), findsOneWidget);
    expect(find.widgetWithText(TextButton, 'Sri Ganesh Electricals'), findsOneWidget);
    expect(find.textContaining('₹', findRichText: true), findsNothing);
    for (final gone in [
      'In stock · Confirmed 2 days ago',
      'Available now',
      'Listed until 31 Mar 2027',
      'Renting this',
      'Class batches',
      'Sign in to call',
      'Directions',
    ]) {
      expect(find.text(gone), findsNothing, reason: gone);
    }
    expect(find.textContaining('Open now'), findsNothing);
  });

  testWidgets('closed for now: the banner, and the price and Call stay (AC-13)', (tester) async {
    await openOfferPage(tester, branch: {'operationalStatus': 'TEMPORARILY_CLOSED'});

    expect(find.text('Temporarily closed'), findsOneWidget);
    expect(find.text('₹1,499', findRichText: true), findsOneWidget);
    expect(find.text('Sign in to call'), findsOneWidget);
  });

  testWidgets('nobody manages it: the notice, the last price with its date, no stock line (AC-5)', (
    tester,
  ) async {
    await openOfferPage(
      tester,
      branch: {'managementStatus': 'UNMANAGED'},
      offer: {
        'stock': null,
        'price': fixedPrice(
          1499,
          changes: {'confirmedAt': '2026-09-01T07:00:00Z', 'freshness': 'STALE'},
        ),
      },
    );

    expect(find.textContaining("isn't currently managed on PeekNear"), findsOneWidget);
    expect(find.text('Last confirmed price (1 Sep 2026)'), findsOneWidget);
    expect(find.textContaining('stock', findRichText: true), findsNothing);
  });

  testWidgets('closed at the moment, or with no hours given, it says no more than that', (
    tester,
  ) async {
    await openOfferPage(
      tester,
      branch: {'hours': weekdayHours(openNow: false, nextChangeAt: null)},
    );
    expect(_label('Closed now'), findsOneWidget);
  });

  testWidgets('with no hours given nothing is said of them', (tester) async {
    await openOfferPage(tester, branch: {'hours': weekdayHours(openNow: null, nextChangeAt: null)});
    expect(find.textContaining('now'), findsNothing);
  });

  testWidgets('without its category: price, stock and Call show, with a line about the details '
      '(AC-14)', (tester) async {
    await openOfferPage(
      tester,
      answers: {
        OffersApp.categoryPath: (_) => const FakeResponse(404, {'code': 'not_found'}),
      },
    );

    expect(find.text('₹1,499', findRichText: true), findsOneWidget);
    expect(find.text("We couldn't load the details."), findsOneWidget);
    expect(find.text('Chargers and cables'), findsNothing);
    expect(find.text('Sign in to call'), findsOneWidget);
  });

  testWidgets('while the category is on its way nothing is said of the details; nor when it has no '
      'label for them', (tester) async {
    final held = Completer<Object?>();
    await openOfferPage(tester, answers: {OffersApp.categoryPath: (_) => held.future});
    expect(find.text('Details'), findsNothing);
    expect(find.text("We couldn't load the details."), findsNothing);

    held.complete(categoryAnswer(changes: {'attributes': <Object>[]}));
    await tester.pumpAndSettle();
    expect(find.text('Chargers and cables'), findsOneWidget);
    expect(find.text('Details'), findsNothing);
  });

  testWidgets('left for half an hour, or past the shop’s next opening or closing, it is all read '
      'again on return, so nothing old reads as current (INV-06)', (tester) async {
    var now = OffersApp.now;
    var stock = {'status': 'IN_STOCK', 'confirmedAt': '2026-12-15T07:00:00Z', 'freshness': 'FRESH'};
    final app = await OffersApp.start(
      tester,
      clock: () => now,
      answers: {
        OffersApp.offerPath: (_) => offerDetailAnswer(changes: {'stock': stock}),
      },
    );
    await app.openOffer();
    int reads(String path) => app.api.requestsTo(path).length;
    Future<void> returnAt(Duration later) async {
      now = OffersApp.now.add(later);
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      await app.settle();
    }

    await returnAt(const Duration(minutes: 29));
    expect((reads(OffersApp.offerPath), reads(OffersApp.branchPath)), (1, 1));

    stock = {...stock, 'freshness': 'STALE'};
    await returnAt(const Duration(minutes: 30));
    expect((reads(OffersApp.offerPath), reads(OffersApp.branchPath)), (2, 2));
    expect(find.text('Stock not recently confirmed'), findsOneWidget);
    expect(find.textContaining('In stock'), findsNothing);

    // Closes at 18:00 in India: 2 h 30 min after the page was opened, 20 min after its last read.
    await returnAt(const Duration(hours: 2, minutes: 10));
    expect(reads(OffersApp.branchPath), 3);
    await returnAt(const Duration(hours: 2, minutes: 30));
    expect(reads(OffersApp.branchPath), 4);
  });
}
