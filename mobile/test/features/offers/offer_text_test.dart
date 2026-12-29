import 'package:flutter_test/flutter_test.dart';
import 'package:intl/date_symbol_data_local.dart';
import 'package:itsnearby/core/offers/offer_reader.dart';
import 'package:itsnearby/core/offers/public_offer.dart';
import 'package:itsnearby/features/customer/offers/fact_text.dart';
import 'package:itsnearby/features/customer/offers/offer_text.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/offers.dart';

// What an offer's page says (ST-066 design §4 and §5), in the web's words.

final _en = lookupAppLocalizations(const Locale('en'));
final _now = DateTime.utc(2026, 12, 15, 10);

OfferDetail _detail(Map<String, Object?> changes) =>
    offerDetailOf(offerDetailAnswer(changes: changes));

const _service = {'confirmedAt': '2026-12-13T07:00:00Z', 'freshness': 'FRESH'};

void main() {
  test('a deposit that is only an amount reads as money, any other as typed (BUG-059)', () {
    const written = {
      '10000': '₹10,000',
      '150000': '₹1,50,000',
      '10,000': '₹10,000',
      ' ₹ 2000 ': '₹2,000',
      '₹2,000, returned the same day': '₹2,000, returned the same day',
      'One month’s rent': 'One month’s rent',
      '2 months': '2 months',
      '1,50,000': '₹1,50,000',
      '150,000': '₹1,50,000',
      '1,0,0,0': '1,0,0,0',
      '10,00,0': '10,00,0',
      'None': 'None',
    };
    expect({for (final typed in written.keys) typed: depositText(typed)}, written);
  });

  test('an amount too long to be a deposit is left as typed (BUG-074)', () {
    const written = {
      '1,00,00,00,000': '₹1,00,00,00,000',
      '1,000,000,000': '₹1,00,00,00,000',
      '1,00,00,00,00,000': '1,00,00,00,00,000',
      '1,000,000,000,000': '1,000,000,000,000',
      // Past what a whole number can hold: reading it as one stopped the item's page.
      '1,000,000,000,000,000,000,000': '1,000,000,000,000,000,000,000',
    };
    expect({for (final typed in written.keys) typed: depositText(typed)}, written);
  });

  setUpAll(initializeDateFormatting);

  test(
    'details: the category’s order, labels and units; a code without words isn’t said (U-9)',
    () {
      final category = offerCategoryOf(categoryAnswer());
      expect(offerFacts(_en, _detail(const {}), category), [
        (label: 'Socket', value: 'USB-C'),
        (label: 'Power', value: '25 W'),
        (label: 'Original', value: 'Yes'),
      ]);
      final odd = _detail({
        'attributes': {'socket': 'MICRO', 'colour': 'red', 'is_original': false},
      });
      expect(offerFacts(_en, odd, category), [(label: 'Original', value: 'No')]);
    },
  );

  test('a number without a unit is said as it is', () {
    final category = offerCategoryOf(
      categoryAnswer(
        changes: {
          'attributes': [
            {'key': 'power', 'label': 'Pieces', 'dataType': 'NUMBER', 'unit': null},
          ],
        },
      ),
    );
    expect(offerFacts(_en, _detail(const {}), category), [(label: 'Pieces', value: '25')]);
  });

  test('a rental’s terms are said as terms, never a second time as details', () {
    final rental = _detail({
      'availability': {'state': 'AVAILABLE'},
      'attributes': {
        'rental_min': 2,
        'rental_min_period': 'WEEK',
        'rental_deposit': '₹2,000',
        'rental_driving_licence': true,
        'rental_id_proof': true,
        'rental_address_proof': true,
        'rental_bring': 'Original licence, not a photo',
      },
    });
    final terms = rentalTermsOf(_en, rental);
    expect((terms.minimum, terms.deposit), ('2 weeks', '₹2,000'));
    expect(terms.bring, [
      'Driving licence',
      'ID proof (such as Aadhaar or passport)',
      'Address proof',
      'Original licence, not a photo',
    ]);
    expect(terms.sharing, isNull);
    expect(terms.included, isEmpty);
    expect(terms.isEmpty, isFalse);
    expect(hasDetails(rental), isFalse);
    final category = offerCategoryOf(
      categoryAnswer(
        changes: {
          'attributes': [
            {'key': 'rental_deposit', 'label': 'Deposit', 'dataType': 'TEXT'},
          ],
        },
      ),
    );
    expect(offerFacts(_en, rental, category), isEmpty);
    expect(hasDetails(_detail(const {})), isTrue);
  });

  test('a term that nobody said, or that can’t be read, isn’t there', () {
    for (final attributes in [
      <String, Object?>{},
      {'rental_min': 0, 'rental_min_period': 'DAY'},
      {'rental_min': 'one', 'rental_min_period': 'DAY'},
      {'rental_min': 1, 'rental_min_period': 'YEAR'},
      {'rental_driving_licence': false, 'stay_sharing': 'MANY'},
    ]) {
      final rental = _detail({'availability': <String, Object?>{}, 'attributes': attributes});
      expect(rentalTermsOf(_en, rental).isEmpty, isTrue, reason: '$attributes');
    }
  });

  test('a room says who shares it and what its rent includes (ST-114)', () {
    for (final (code, words) in [
      ('SINGLE', 'Not shared'),
      ('DOUBLE', 'Two people share it'),
      ('TRIPLE', 'Three people share it'),
      ('FOUR_OR_MORE', 'Four or more people share it'),
    ]) {
      final terms = rentalTermsOf(
        _en,
        _detail({
          'availability': {'state': 'AVAILABLE'},
          'stay': {
            'for': 'MEN',
            'included': ['LAUNDRY', 'FOOD'],
          },
          'attributes': {'stay_sharing': code},
        }),
      );
      expect(terms.sharing, words);
      expect(terms.included, ['Food', 'Laundry']);
    }
  });

  test('who it is from: sold, provided, rented or run', () {
    expect(sellerHeading(_en, _detail(const {})), 'Sold by');
    expect(sellerHeading(_en, _detail({'serviceDetails': _service})), 'Provided by');
    const rental = {
      'serviceDetails': _service,
      'availability': {'state': 'AVAILABLE'},
    };
    expect(sellerHeading(_en, _detail(rental)), 'Rented by');
    expect(
      sellerHeading(
        _en,
        _detail({
          ...rental,
          'stay': {'for': 'WOMEN'},
        }),
      ),
      'Run by',
    );
  });

  test('the description in the app’s language, else in the other (AC-12)', () {
    final both = _detail({'description': 'Fast', 'descriptionKn': 'ವೇಗ'});
    expect((descriptionOf(both, 'en'), descriptionOf(both, 'kn')), ('Fast', 'ವೇಗ'));
    final kannada = _detail({'description': null, 'descriptionKn': 'ವೇಗ'});
    expect(descriptionOf(kannada, 'en'), 'ವೇಗ');
    final english = _detail({'description': 'Fast', 'descriptionKn': null});
    expect(descriptionOf(english, 'kn'), 'Fast');
    expect(descriptionOf(_detail({'description': null}), 'en'), isNull);
  });

  test('when a service’s details were confirmed; a product says nothing', () {
    String? said(Object? details) =>
        serviceConfirmedText(_en, _detail({'serviceDetails': details}), _now);
    expect(said(_service), 'Service details: Confirmed 2 days ago');
    expect(
      said({'confirmedAt': '2026-01-01T00:00:00Z', 'freshness': 'STALE'}),
      'Service details: Not recently confirmed',
    );
    expect(
      said({'confirmedAt': '2026-08-17T10:00:00Z', 'freshness': 'AGING'}),
      'Service details: Confirmed 120 days ago – may have changed',
    );
    expect(said({'confirmedAt': null, 'freshness': 'FRESH'}), isNull);
    expect(said(null), isNull);
  });

  test('beside a rental’s state: when it was said, or to call (DEC-086)', () {
    String note(RentalState state, String? confirmedAt) =>
        rentalNote(_en, CardRental(state: state, confirmedAt: confirmedAt), _now);
    const twoHoursAgo = '2026-12-15T08:00:00Z';
    expect(note(RentalState.available, twoHoursAgo), 'Confirmed 2 hours ago');
    expect(note(RentalState.fromDate, '2026-12-12T08:00:00Z'), 'Confirmed 3 days ago');
    expect(note(RentalState.available, null), 'Call to check.');
    expect(
      note(RentalState.notConfirmed, '2026-12-01T08:00:00Z'),
      'Last confirmed 14 days ago. Call to check.',
    );
    expect(note(RentalState.notConfirmed, twoHoursAgo), 'Call to check.');
    expect(note(RentalState.notConfirmed, null), 'Call to check.');
    expect(note(RentalState.dueBack, '2026-12-01T08:00:00Z'), 'Call to check.');
  });

  test('a class’s batch: its days, times, ages and level; a new code is left out (AC-16)', () {
    ({String days, String times}) said({String? age, String? level}) => batchText(
      _en,
      OfferBatch(
        days: const [1, 3],
        startTime: '18:00',
        endTime: '19:30',
        ageGroup: age,
        level: level,
      ),
    );
    String times(String more) => '6:00\u202fPM – 7:30\u202fPM$more';

    expect(said(), (days: 'Monday, Wednesday', times: times('')));
    for (final (code, words) in [
      ('UNDER_5', 'Under 5'),
      ('AGE_5_TO_12', '5 to 12 years'),
      ('AGE_13_TO_17', '13 to 17 years'),
      ('ADULTS', 'Adults'),
      ('ALL_AGES', 'All ages'),
    ]) {
      expect(said(age: code).times, times(' · $words'));
    }
    for (final (code, words) in [
      ('BEGINNER', 'Beginner'),
      ('INTERMEDIATE', 'Intermediate'),
      ('ADVANCED', 'Advanced'),
      ('ALL_LEVELS', 'All levels'),
    ]) {
      expect(said(level: code).times, times(' · $words'));
    }
    expect(said(age: 'SENIORS', level: 'EXPERT').times, times(''));
  });
}
