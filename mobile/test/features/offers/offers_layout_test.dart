import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/look/brand_bar.dart';
import 'package:itsnearby/features/customer/offers/price_block.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/branch_profile.dart';
import '../../support/offers.dart';
import '../../support/offers_app.dart';
import '../results/results_test_app.dart';

// The offer screens on a phone 360 dp wide, in the app's own letters at 1.0, 1.5 and 2.0 times
// their size, with the longest things a provider can write (ST-066 design §8; NFR-11, WCAG 1.4.4):
// nothing runs over an edge, and every control keeps its 48 dp.

const _long = 'Thermostaticshowermixervalveassembly';

const _worstOffer = {
  'title': '$_long with $_long',
  'brand': _long,
  'model': _long,
  'price': {
    'type': 'STARTING_AT',
    'amount': 12500000,
    'maxAmount': 99999999,
    'unit': 'squarefootinstalled',
    'confirmedAt': '2026-12-06T07:00:00Z',
    'freshness': 'AGING',
    'mrp': 99999999,
  },
  'stock': {'status': 'ON_ORDER', 'confirmedAt': '2026-12-06T07:00:00Z', 'freshness': 'AGING'},
  'validUntil': '2027-03-31T18:29:59Z',
  'description': '$_long $_long',
  'availability': {'state': 'NOT_CONFIRMED', 'confirmedAt': '2026-12-01T07:00:00Z'},
  'stay': {
    'for': 'ANYONE',
    'included': ['FOOD', 'WIFI', 'AC', 'ATTACHED_BATHROOM', 'LAUNDRY', 'HOUSEKEEPING'],
  },
  'attributes': {
    'socket': 'USB_C',
    'power': _long,
    'stay_sharing': 'FOUR_OR_MORE',
    'rental_min': 999,
    'rental_min_period': 'MONTH',
    'rental_deposit': _long,
    'rental_id_proof': true,
    'rental_bring': _long,
  },
  'serviceDetails': {'confirmedAt': '2026-12-13T07:00:00Z', 'freshness': 'FRESH'},
  'batches': [
    {
      'days': ['MON', 'TUE', 'WED', 'THU', 'FRI', 'SAT', 'SUN'],
      'startTime': '18:00',
      'endTime': '19:00',
      'ageGroup': 'AGE_13_TO_17',
      'level': 'INTERMEDIATE',
      'note': _long,
    },
  ],
};

void _usePhone(WidgetTester tester, double textScale) {
  tester.view.physicalSize = const Size(360, 740);
  tester.view.devicePixelRatio = 1;
  tester.platformDispatcher.textScaleFactorTestValue = textScale;
  addTearDown(tester.view.reset);
  addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
}

/// Scrolls the page to its end, a screen at a time, so that every part of it is laid out.
Future<void> _toTheEnd(WidgetTester tester) async {
  final page = find.byWidgetPredicate(
    (widget) => widget is Scrollable && widget.axisDirection == AxisDirection.down,
  );
  for (var screen = 0; screen < 25; screen++) {
    await tester.drag(page.first, const Offset(0, -400));
    await tester.pump(const Duration(milliseconds: 50));
    expect(tester.takeException(), isNull);
  }
  await tester.pumpAndSettle();
}

void _expectTargets(WidgetTester tester) {
  for (final type in [FilledButton, OutlinedButton, TextButton, IconButton]) {
    for (final element in find.byType(type).evaluate()) {
      final size = (element.renderObject! as RenderBox).size;
      expect(size.height, greaterThanOrEqualTo(48), reason: '$type');
    }
  }
}

void main() {
  setUpAll(() async {
    final inter = FontLoader('Inter');
    for (final weight in ['Regular', 'SemiBold', 'Bold', 'ExtraBold']) {
      inter.addFont(rootBundle.load('assets/fonts/Inter-$weight.ttf'));
    }
    await inter.load();
  });

  final seller = offerDetailAnswer()['branch']! as Map<String, Object?>;
  final worstBranch = {
    ...signedInChanges,
    'name': _long,
    'businessName': '$_long $_long',
    'offersPreview': [offerCard(1, changes: _worstOffer), offerCard(2)],
  };

  for (final textScale in [1.0, 1.5, 2.0]) {
    group('at $textScale times the letters', () {
      Future<OffersApp> start(WidgetTester tester) {
        _usePhone(tester, textScale);
        return OffersApp.start(
          tester,
          signedInAs: 'refresh-0',
          answers: {
            OffersApp.branchPath: (_) => branchAnswer(changes: worstBranch),
            OffersApp.offerPath: (_) => offerDetailAnswer(
              changes: {
                ..._worstOffer,
                'branch': {...seller, 'name': _long, 'localityName': _long},
              },
            ),
            OffersApp.offersPath: (_) => {
              'items': [offerCard(1, changes: _worstOffer), offerCard(2)],
              'nextCursor': null,
            },
          },
        );
      }

      testWidgets('the offer’s page', (tester) async {
        final app = await start(tester);
        await app.openOffer();
        expect(tester.takeException(), isNull);
        _expectTargets(tester);
        await _toTheEnd(tester);
        // The last line stands clear of the buttons at the bottom.
        final report = tester.getRect(find.text('Report wrong info'));
        final call = tester.getRect(find.textContaining('Call +91'));
        expect(report.bottom, lessThanOrEqualTo(call.top));
        _expectTargets(tester);
      });

      testWidgets('the shop’s page and its list', (tester) async {
        final app = await start(tester);
        await app.openShop();
        expect(tester.takeException(), isNull);
        await _toTheEnd(tester);
        _expectTargets(tester);
        await app.openList();
        expect(tester.takeException(), isNull);
        await _toTheEnd(tester);
      });

      testWidgets('the search card', (tester) async {
        _usePhone(tester, textScale);
        final app = await ResultsApp.open(
          tester,
          answer: (_) => resultsPage([
            resultCard(
              1,
              changes: {
                ..._worstOffer,
                'name': _long,
                'localityName': _long,
                'isVerifiedProvider': true,
                'contactAccess': 'SIGN_IN_REQUIRED',
              },
            ),
          ]),
        );
        await app.search('bulb');
        expect(tester.takeException(), isNull);
        await _toTheEnd(tester);
        _expectTargets(tester);
        expect(find.byType(BrandLogo).hitTestable(), findsOneWidget);
      });
    });
  }

  testWidgets('Call with its number and Directions share a line, each on one line of its own', (
    tester,
  ) async {
    _usePhone(tester, 1);
    final app = await OffersApp.start(
      tester,
      signedInAs: 'refresh-0',
      answers: {
        OffersApp.branchPath: (_) => branchAnswer(
          changes: {
            ...signedInChanges,
            'contacts': [
              {'kind': 'PHONE', 'value': '+919845012345', 'isPrimary': true},
            ],
          },
        ),
      },
    );
    await app.openOffer();

    final call = tester.getRect(find.widgetWithText(FilledButton, 'Call +91 98450 12345'));
    final directions = tester.getRect(find.widgetWithText(OutlinedButton, 'Directions'));
    expect(call.center.dy, directions.center.dy);
    expect((call.height, directions.height), (48, 48));
    // Two lines would fit in 48 dp too, so the words are measured: a line of theirs is 19 high.
    for (final words in ['Call +91 98450 12345', 'Directions']) {
      expect(tester.getSize(find.text(words)).height, lessThan(25), reason: '$words, on one line');
    }
    expect(call.left, 12);
    expect(directions.right, 348);
  });

  testWidgets('with WhatsApp too, Call has a line of its own over the other two', (tester) async {
    _usePhone(tester, 1);
    final app = await OffersApp.start(
      tester,
      signedInAs: 'refresh-0',
      answers: {OffersApp.branchPath: (_) => branchAnswer(changes: signedInChanges)},
    );
    await app.openOffer();

    final call = tester.getRect(find.widgetWithText(FilledButton, 'Call +91 98450 12345'));
    final whatsApp = tester.getRect(find.widgetWithText(OutlinedButton, 'WhatsApp'));
    final directions = tester.getRect(find.widgetWithText(OutlinedButton, 'Directions'));
    expect((call.left, call.right), (12, 348));
    expect(whatsApp.top, greaterThan(call.bottom));
    expect(directions.center.dy, whatsApp.center.dy);
  });

  testWidgets('the price stands at the end of the line; with large letters under the name', (
    tester,
  ) async {
    Future<(Rect, Rect)> placesAt(double textScale) async {
      _usePhone(tester, textScale);
      await tester.pumpWidget(
        MaterialApp(
          theme: ThemeData(fontFamily: 'Inter'),
          home: const Scaffold(
            body: TitleWithPrice(title: 'Fan', price: '₹1,499', priceDetails: ['Confirmed']),
          ),
        ),
      );
      return (tester.getRect(find.text('Fan')), tester.getRect(find.text('₹1,499')));
    }

    final (name, price) = await placesAt(1);
    expect(price.top, lessThan(name.bottom));
    expect(price.right, 360);
    final (largeName, largePrice) = await placesAt(2);
    expect(largePrice.top, greaterThanOrEqualTo(largeName.bottom));
    expect(largePrice.left, 0);
  });
}
