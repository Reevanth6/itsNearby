import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/search/card_rental.dart';

// ST-112 (RENT-06, DEC-086): a rental's part of a search card, checked before it is shown (CS-17).

void main() {
  test('reads what the API says of a rental', () {
    final rental = cardRentalOf({
      'state': 'FROM_DATE',
      'availableFrom': '2026-12-28',
      'confirmedAt': '2026-12-25T06:00:00Z',
      'minimum': 2,
      'minimumPeriod': 'WEEK',
      'papers': ['ID_PROOF', 'PASSPORT', 'DRIVING_LICENCE'],
    })!;

    expect(rental.state, RentalState.fromDate);
    expect(rental.availableFrom, '2026-12-28');
    expect(rental.confirmedAt, '2026-12-25T06:00:00Z');
    expect(rental.shortest, (count: 2, period: RentalPeriod.week));
    // In the card's order, without one it has no words for.
    expect(rental.papers, [RentalPaper.drivingLicence, RentalPaper.idProof]);
  });

  test('an offer that is no rental has none', () => expect(cardRentalOf(null), isNull));

  test('what it cannot read is not confirmed, never available (INV-06)', () {
    for (final odd in <Object>[
      'AVAILABLE',
      <String, dynamic>{},
      {'state': 'SOLD'},
      {'state': 'FROM_DATE'},
      {'state': 'DUE_BACK', 'availableFrom': 'soon'},
      {'state': 'FROM_DATE', 'availableFrom': 20261228},
    ]) {
      final rental = cardRentalOf(odd is Map ? Map<String, dynamic>.from(odd) : odd)!;
      expect(rental.state, RentalState.notConfirmed, reason: '$odd');
      expect(rental.availableFrom, isNull);
      expect(rental.papers, isEmpty);
    }
  });

  test('a date only goes with a state that needs one', () {
    final rental = cardRentalOf({'state': 'AVAILABLE', 'availableFrom': '2026-12-28'})!;

    expect(rental.state, RentalState.available);
    expect(rental.availableFrom, isNull);
  });

  test('a shortest rental is a whole number from 1 to 999 and a period it knows', () {
    for (final (minimum, period) in [
      (0, 'DAY'),
      (1000, 'DAY'),
      (1.5, 'DAY'),
      ('2', 'DAY'),
      (2, 'NIGHT'),
      (2, null),
      (null, 'DAY'),
    ]) {
      final rental = cardRentalOf({
        'state': 'AVAILABLE',
        'minimum': minimum,
        'minimumPeriod': period,
      })!;
      expect(rental.shortest, isNull, reason: '$minimum $period');
    }
  });

  test('reads a room: who can stay and what is included, without what it has no words for', () {
    CardStay? stayOf(Object? stay) => cardRentalOf({'state': 'AVAILABLE', 'stay': stay})!.stay;

    final room = stayOf({
      'for': 'WOMEN',
      'included': ['WIFI', 'POOL', 'FOOD'],
    })!;
    expect(room.guests, StayGuests.women);
    expect(room.included, [StayInclusion.food, StayInclusion.wifi]);
    final odd = stayOf({'for': 'CATS', 'included': 'FOOD'})!;
    expect(odd.guests, isNull);
    expect(odd.included, isEmpty);
    expect(stayOf(null), isNull);
    expect(stayOf('WOMEN'), isNull);
  });
}
