import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/look/state_label.dart';

import '../../support/branch_profile.dart';
import '../../support/offers.dart';
import '../../support/offers_app.dart';

// An offer's page for the kinds that say more than a product: a rental, a room in a PG, a class or
// another service (ST-066 design §4 and §5, ST-110, ST-111, ST-114).

const _pm = '\u202fPM';

Finder _label(String text) => find.widgetWithText(StateLabel, text);

final _seller = offerDetailAnswer()['branch']! as Map<String, Object?>;

void main() {
  testWidgets('a rental: whether it can be had, its terms, and who rents it out (ST-110, ST-111)', (
    tester,
  ) async {
    await openOfferPage(
      tester,
      offer: {
        'title': 'Honda Activa 6G',
        'stock': null,
        'price': fixedPrice(400, changes: {'unit': 'day'}),
        'availability': {'state': 'AVAILABLE', 'confirmedAt': '2026-12-15T08:00:00Z'},
        'serviceDetails': {'confirmedAt': '2026-12-15T08:00:00Z', 'freshness': 'FRESH'},
        'attributes': {
          'rental_min': 1,
          'rental_min_period': 'DAY',
          'rental_deposit': '2000',
          'rental_driving_licence': true,
          'rental_id_proof': true,
        },
      },
    );

    expect(find.text('₹400 / day', findRichText: true), findsOneWidget);
    expect(_label('Available now'), findsOneWidget);
    expect(find.text('Confirmed 2 hours ago'), findsOneWidget);
    expect(find.text('Renting this'), findsOneWidget);
    expect(find.text('Shortest rental'), findsOneWidget);
    expect(find.text('1 day'), findsOneWidget);
    expect(find.text('₹2,000'), findsOneWidget);
    expect(find.text('Paid to the shop, not through StepNear.'), findsOneWidget);
    expect(find.text('Driving licence'), findsOneWidget);
    expect(find.text('ID proof (such as Aadhaar or passport)'), findsOneWidget);
    expect(find.text('Rented by'), findsOneWidget);
    expect(find.text('Details'), findsNothing);
    expect(find.text('Service details: Confirmed 2 hours ago'), findsOneWidget);
  });

  testWidgets('a room in a PG that keeps its address: who can stay, a rent for one person, and to '
      'call for the address (ST-114, DEC-091, AC-10)', (tester) async {
    await openOfferPage(
      tester,
      branch: {...serviceAreaChanges, 'isStay': true},
      offer: {
        'title': 'Double sharing room',
        'stock': null,
        'price': fixedPrice(9500, changes: {'unit': 'month'}),
        'availability': {'state': 'FROM_DATE', 'availableFrom': '2027-01-05'},
        'stay': {
          'for': 'WOMEN',
          'included': ['FOOD', 'WIFI'],
        },
        'attributes': {
          'stay_sharing': 'DOUBLE',
          'rental_min': 3,
          'rental_min_period': 'MONTH',
          'rental_deposit': 'One month’s rent',
        },
      },
    );

    expect(_label('Women only'), findsOneWidget);
    expect(find.text('₹9,500 / month for one person', findRichText: true), findsOneWidget);
    expect(_label('Available from 5 Jan 2027'), findsOneWidget);
    expect(find.text('Call to check.'), findsOneWidget);
    expect(find.text('Staying here'), findsOneWidget);
    expect(find.text('Two people share it'), findsOneWidget);
    expect(find.text('Food'), findsOneWidget);
    expect(find.text('Shortest stay'), findsOneWidget);
    expect(find.text('Paid to the PG, not through StepNear.'), findsOneWidget);
    expect(find.text('Run by'), findsOneWidget);
    expect(find.text('In Koramangala. Call for the address.'), findsOneWidget);
    expect(find.text('Directions'), findsNothing);
  });

  testWidgets('a service apartment is paid to its host, not to a PG (BUG-042)', (tester) async {
    await openOfferPage(
      tester,
      offer: {
        'kind': 'SERVICE',
        'stock': null,
        'price': fixedPrice(2500, changes: {'unit': 'day'}),
        'availability': {'state': 'AVAILABLE_NOW'},
        'stay': {
          'included': ['WIFI'],
        },
        'attributes': {'rental_deposit': '₹5,000'},
      },
    );

    expect(find.text('Paid to the host, not through StepNear.'), findsOneWidget);
    expect(find.textContaining('PG'), findsNothing);
  });

  testWidgets('a private PG without a known area says to call for its address', (tester) async {
    await openOfferPage(
      tester,
      branch: {...serviceAreaChanges, 'isStay': true},
      offer: {
        'branch': {..._seller, 'localityName': null},
      },
    );

    expect(find.text('Call for the address'), findsOneWidget);
  });

  testWidgets('one without a phone doesn’t ask anyone to call (BUG-035)', (tester) async {
    await openOfferPage(tester, branch: {...serviceAreaChanges, 'isStay': true, 'hasPhone': false});

    expect(find.text('Koramangala'), findsOneWidget);
    expect(find.textContaining('Call for the address'), findsNothing);
    expect(find.text('Sign in to call'), findsNothing);
  });

  testWidgets('a class shows its batches, with nothing to book (AC-16, D001)', (tester) async {
    await openOfferPage(
      tester,
      offer: {
        'serviceDetails': {'confirmedAt': null, 'freshness': 'STALE'},
        'stock': null,
        'batches': [
          {
            'days': ['MON', 'WED'],
            'startTime': '18:00',
            'endTime': '19:00',
            'ageGroup': 'ADULTS',
            'level': 'BEGINNER',
            'note': 'Bring a mat',
          },
          {
            'days': ['SAT'],
            'startTime': '07:00',
            'endTime': '08:00',
          },
        ],
      },
    );

    expect(find.text('Provided by'), findsOneWidget);
    expect(find.text('For information only. Call to join.'), findsOneWidget);
    expect(find.text('Monday, Wednesday'), findsOneWidget);
    expect(find.text('6:00$_pm – 7:00$_pm · Adults · Beginner'), findsOneWidget);
    expect(find.text('Bring a mat'), findsOneWidget);
    expect(find.text('Saturday'), findsOneWidget);
    // Said over the first thing it is about (design §12 item 6).
    final confirmed = tester.getRect(find.text('Service details: Not recently confirmed'));
    expect(confirmed.bottom, lessThan(tester.getRect(find.text('Description')).top));
    expect(confirmed.top, greaterThan(tester.getRect(find.text('Provided by')).bottom));
  });

  testWidgets('a service with nothing said of it doesn’t say when that was confirmed', (
    tester,
  ) async {
    await openOfferPage(
      tester,
      offer: {
        'serviceDetails': {'confirmedAt': '2026-12-13T07:00:00Z', 'freshness': 'FRESH'},
        'description': null,
        'attributes': <String, Object?>{},
      },
    );

    expect(find.text('Provided by'), findsOneWidget);
    expect(find.textContaining('Service details'), findsNothing);
  });

  testWidgets('open, but its provider is away: both are said, and not in green (PROV-06)', (
    tester,
  ) async {
    await openOfferPage(
      tester,
      branch: {
        'liveStatus': {
          'status': 'UNAVAILABLE',
          'isCurrent': true,
          'setAt': '2026-12-15T09:00:00Z',
          'expiresAt': '2026-12-15T12:00:00Z',
        },
      },
    );

    StateLabel label(String text) => tester.widget(_label(text));
    expect(label('Open now · Closes 6:00$_pm').tone, LabelTone.careful);
    expect(label('Not available right now · Updated 1 hour ago').tone, LabelTone.careful);
  });
}
