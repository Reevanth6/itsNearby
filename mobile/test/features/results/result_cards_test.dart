import 'package:flutter/semantics.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/isolated.dart';
import 'package:itsnearby/core/look/state_label.dart';

import '../../support/tap_reach.dart';
import '../../support/url_launcher.dart';
import 'results_test_app.dart';

// SCR-MC-05 on Android (ST-036, ST-097): what one card says, to the eye and to a screen reader.

void main() {
  testWidgets('each card is read as one node: title, price, stock, distance, labels '
      '(a11y.result_card)', (tester) async {
    final semantics = tester.ensureSemantics();
    final app = await ResultsApp.open(
      tester,
      answer: (_) => resultsPage([
        resultCard(
          1,
          changes: {
            'price': {
              'type': 'FIXED',
              'amount': 150000,
              'confirmedAt': '2026-12-05T10:00:00Z',
              'freshness': 'FRESH',
            },
            'stock': {
              'status': 'IN_STOCK',
              'confirmedAt': '2026-12-07T07:00:00Z',
              'freshness': 'FRESH',
            },
            'name': 'Sri Ganesh Electricals',
            'localityName': 'Koramangala',
            'distanceKm': 0.84,
            'isVerifiedProvider': true,
            'brand': 'Philips',
            'categories': [
              {'id': 'cat-1', 'name': 'Lighting'},
            ],
            'rating': {
              'platform': {'avg': 4.25, 'count': 12},
            },
          },
        ),
      ]),
    );

    await app.search('bulb');

    expect(
      find.bySemanticsLabel(
        'Bulb 1, ₹1,50,000, Confirmed 2 days ago, In stock · Confirmed 3 hours ago, '
        'Sri Ganesh Electricals, Koramangala, 840 m, Provider confirmed, Verified business',
      ),
      findsOneWidget,
    );
    // An offer's title says what it is; its shop has a line of its own (DEC-095), and where it is
    // another (ST-097).
    expect(find.text('Philips'), findsOneWidget);
    expect(
      find.text('${isolated('Sri Ganesh Electricals')}\nKoramangala · 840 m', findRichText: true),
      findsOneWidget,
    );
    expect(find.text('₹1,50,000'), findsOneWidget);
    expect(find.text('Confirmed 2 days ago'), findsOneWidget);
    expect(find.text('In stock · Confirmed 3 hours ago'), findsOneWidget);
    expect(find.text('4.3 out of 5, PeekNear reviews: 12'), findsOneWidget);
    semantics.dispose();
  });

  testWidgets('BUG-101: the verified mark says what it means, to a finger and to TalkBack', (
    tester,
  ) async {
    final semantics = tester.ensureSemantics();
    final opened = mockUrlLauncher();
    final app = await ResultsApp.open(
      tester,
      answer: (_) => resultsPage([
        resultCard(1, kind: 'PROVIDER', changes: {'isVerifiedProvider': true}),
        resultCard(2, kind: 'PROVIDER'),
      ]),
    );
    await app.search('electrician');

    await tester.tap(find.text('Verified business'));
    await tester.pumpAndSettle();
    expect(opened, ['http://10.0.2.2:3000/en/legal/verified-business']);

    // A finger has 48 dp for it, whatever stands above and below (BUG-111).
    await expectWholeTapHeight(
      tester,
      find.text('Verified business'),
      expectTapped: (taps) => expect(opened, hasLength(1 + taps)),
    );

    // The card is one button, so TalkBack has the meaning among the card's actions.
    const action = CustomSemanticsAction(label: 'What “Verified business” means');
    final card = tester.getSemantics(find.bySemanticsLabel(RegExp('Verified business')));
    expect(card, isSemantics(customActions: [action]));
    tester.semantics.customAction(find.semantics.byLabel(RegExp('Verified business')), action);
    await tester.pumpAndSettle();
    expect(opened, hasLength(4));
    semantics.dispose();
  });

  testWidgets('a business’s card says what it is by its categories, and names itself once', (
    tester,
  ) async {
    final app = await ResultsApp.open(
      tester,
      answer: (_) => resultsPage([
        resultCard(
          1,
          kind: 'PROVIDER',
          changes: {
            'localityName': 'Koramangala',
            'categories': [
              {'id': 'cat-1', 'name': 'Electricians'},
              {'id': 'cat-2', 'name': 'Electrical shops'},
            ],
          },
        ),
      ]),
    );

    await app.search('electrician');

    expect(find.text('Shop 1'), findsOneWidget);
    expect(find.text('Electricians · Electrical shops'), findsOneWidget);
    expect(find.text('Koramangala · 1.5 km', findRichText: true), findsOneWidget);
  });

  testWidgets('a card says whether the business is open, after its stock (ST-097)', (tester) async {
    final app = await ResultsApp.open(
      tester,
      answer: (_) => resultsPage([
        resultCard(
          1,
          changes: {
            'openNow': true,
            'todayHours': [
              {'opensAt': '00:00', 'closesAt': '24:00'},
            ],
            'stock': {'status': 'IN_STOCK', 'freshness': 'FRESH'},
          },
        ),
        resultCard(2, kind: 'PROVIDER', changes: {'openNow': false}),
      ]),
    );

    await app.search('bulb');

    LabelTone toneOf(String text) =>
        tester.widget<StateLabel>(find.widgetWithText(StateLabel, text)).tone;
    expect(toneOf('Open now'), LabelTone.good);
    expect(toneOf('Closed now'), LabelTone.plain);
    expect(find.bySemanticsLabel(RegExp('^Bulb 1, In stock.*, Open now, 1.5 km')), findsOneWidget);
  });

  testWidgets('a distance to a point found from an address shows "~" and TalkBack hears "About" '
      '(ST-051 UX §12/§19)', (tester) async {
    final semantics = tester.ensureSemantics();
    final app = await ResultsApp.open(
      tester,
      answer: (_) => resultsPage([
        resultCard(1, changes: {'distanceKm': 2.43, 'isLocationApproximate': true}),
      ]),
    );

    await app.search('bulb');

    expect(find.text('~2.4 km'), findsOneWidget);
    expect(find.bySemanticsLabel('Bulb 1, About 2.4 km'), findsOneWidget);
    semantics.dispose();
  });

  testWidgets('stale stock says so in place of its status, and an unmanaged listing says it '
      '(01 §3.3)', (tester) async {
    final app = await ResultsApp.open(
      tester,
      answer: (_) => resultsPage([
        resultCard(
          1,
          changes: {
            'stock': {'status': 'IN_STOCK', 'freshness': 'STALE'},
            'price': {'type': 'STARTING_AT', 'amount': 99.5, 'freshness': 'STALE'},
            'managementStatus': 'UNMANAGED',
          },
        ),
      ]),
    );

    await app.search('bulb');

    expect(find.text('Stock not recently confirmed', findRichText: true), findsOneWidget);
    expect(find.text('Starting at ₹99.5'), findsOneWidget);
    expect(find.text('Not recently confirmed'), findsOneWidget);
    expect(find.text('Not managed by owner'), findsOneWidget);
    expect(find.text('Provider confirmed'), findsNothing);
  });
}
