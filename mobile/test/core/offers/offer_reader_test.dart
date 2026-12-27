import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/offers/offer_reader.dart';
import 'package:itsnearby/core/offers/public_offer.dart';
import 'package:itsnearby/core/search/search_values.dart';

import '../../support/offers.dart';
import '../../support/test_app.dart';

// The public offer answers, read field by field (CS-17; ST-066 design §5): what can't be read is
// left out or refused, never shown as something else.

PublicOffer _only(Map<String, Object?> card) => offersPreviewOf([card]).offers.single;

void main() {
  group('a business’s preview (API-21.1)', () {
    test('keeps an offer’s fields', () {
      final offer = _only(
        offerCard(
          1,
          title: 'Ceiling fan',
          changes: {
            'brand': 'Usha',
            'model': 'Swift',
            'validUntil': '2027-03-31T18:29:59Z',
            'price': {
              'type': 'STARTING_AT',
              'amount': 199,
              'maxAmount': 499,
              'unit': 'piece',
              'confirmedAt': '2026-12-06T07:00:00Z',
              'freshness': 'AGING',
            },
          },
        ),
      );

      expect((offer.id, offer.slug, offer.title), (offerId, 'offer-1', 'Ceiling fan'));
      expect((offer.brand, offer.model), ('Usha', 'Swift'));
      expect(offer.validUntil, DateTime.utc(2027, 3, 31, 18, 29, 59));
      expect(offer.price.type, PriceType.startingAt);
      expect((offer.price.amountInr, offer.price.maxAmountInr), (199, 499));
      expect((offer.price.unit, offer.price.freshness), ('piece', Freshness.aging));
      expect(offer.stock?.status, StockStatus.inStock);
      expect(offer.rental, isNull);
    });

    test('a quote keeps no figure, whatever came with it (CAT-02.1, AC-4)', () {
      final price = _only(
        offerCard(
          1,
          changes: {
            'price': {
              'type': 'QUOTE',
              'amount': 500,
              'maxAmount': 900,
              'unit': 'visit',
              'minHours': 2,
              'freshness': 'FRESH',
            },
          },
        ),
      ).price;

      expect([
        price.amountInr,
        price.maxAmountInr,
        price.unit,
        price.minHours,
      ], everyElement(isNull));
    });

    test('a rental’s state and a room’s guests come from two fields (ST-111, ST-114)', () {
      final room = _only(
        offerCard(
          1,
          changes: {
            'availability': {'state': 'FROM_DATE', 'availableFrom': '2027-01-05'},
            'stay': {
              'for': 'WOMEN',
              'included': ['WIFI', 'FOOD'],
            },
          },
        ),
      ).rental!;
      expect((room.state, room.availableFrom), (RentalState.fromDate, '2027-01-05'));
      expect(room.stay?.guests, StayGuests.women);
      expect(room.stay?.included, [StayInclusion.food, StayInclusion.wifi]);

      // One that can't be read is not confirmed, never available (INV-06).
      final odd = _only(offerCard(1, changes: {'availability': 'AVAILABLE'})).rental!;
      expect((odd.state, odd.stay), (RentalState.notConfirmed, null));
    });

    test('10 may not be all; fewer are', () {
      OffersPreview previewOf(int count) =>
          offersPreviewOf([for (var number = 1; number <= count; number++) offerCard(number)]);
      expect(previewOf(9).mayHaveMore, isFalse);
      expect(previewOf(10).mayHaveMore, isTrue);
      expect(offersPreviewOf(<Object>[]).isUnreadable, isFalse);
    });

    test('an offer of another shape is left out and reported; when all are, it says so', () {
      final reported = collectReportedErrors();
      final preview = offersPreviewOf([
        offerCard(1),
        null,
        offerCard(2, changes: {'id': ''}),
        offerCard(3, changes: {'title': null}),
        offerCard(4, changes: {'price': fixedPrice(-1)}),
        offerCard(
          5,
          changes: {
            'price': fixedPrice(1, changes: {'freshness': 'WARM'}),
          },
        ),
        offerCard(
          6,
          changes: {
            'price': fixedPrice(1, changes: {'type': 'BARTER'}),
          },
        ),
        offerCard(
          7,
          changes: {
            'price': fixedPrice(1, changes: {'confirmedAt': 5}),
          },
        ),
        offerCard(8, changes: {'price': 'cheap'}),
      ]);
      expect(preview.offers.map((offer) => offer.id), [offerId]);
      expect(preview.isUnreadable, isFalse);
      expect(offersPreviewOf([null]).isUnreadable, isTrue);
      expect(reported, hasLength(2));
      expect(offersPreviewOf(null).isUnreadable, isTrue);
    });

    test('a stock, a date or a limit that can’t be read isn’t shown', () {
      for (final stock in [
        'IN_STOCK',
        {'status': 'PLENTY', 'freshness': 'FRESH'},
        {'status': 'IN_STOCK', 'freshness': 'WARM'},
        {'status': 'IN_STOCK', 'freshness': 'FRESH', 'confirmedAt': 5},
      ]) {
        expect(_only(offerCard(1, changes: {'stock': stock})).stock, isNull);
      }
      expect(_only(offerCard(1, changes: {'validUntil': 'soon'})).validUntil, isNull);
      expect(_only(offerCard(1, changes: {'validUntil': 7})).validUntil, isNull);
      for (final (sent, kept) in [(2, 2), (0, null), (1.5, null), ('2', null)]) {
        final price = fixedPrice(300, changes: {'type': 'HOURLY', 'minHours': sent});
        expect(_only(offerCard(1, changes: {'price': price})).price.minHours, kept);
      }
      final price = fixedPrice(300, changes: {'type': 'STARTING_AT', 'maxAmount': -5});
      expect(_only(offerCard(1, changes: {'price': price})).price.maxAmountInr, isNull);
    });
  });

  group('a page of the list (API-21.2)', () {
    test('holds its offers and the next page’s cursor', () {
      final page = offersPageOf({
        'items': [offerCard(1), offerCard(2)],
        'nextCursor': 'c2',
      });
      expect((page.offers.length, page.nextCursor), (2, 'c2'));
      expect(offersPageOf({'items': <Object>[], 'nextCursor': null}).offers, isEmpty);
    });

    test('is refused without a list, or when no offer of it can be read: never "empty"', () {
      expect(() => offersPageOf({'items': 'none'}), throwsFormatException);
      final reported = collectReportedErrors();
      expect(
        () => offersPageOf({
          'items': [null],
        }),
        throwsFormatException,
      );
      expect(reported, hasLength(1));
    });
  });

  group('an offer’s own answer (API-21.3)', () {
    test('keeps its texts, attributes, MRP and business', () {
      final detail = offerDetailOf(offerDetailAnswer(changes: {'descriptionKn': 'ಚಾರ್ಜರ್'}));

      expect(detail.offer.title, 'Samsung 25W Super Fast Charger');
      expect((detail.categoryId, detail.mrpInr), (categoryId, 1999));
      expect(detail.attributes, {'socket': 'USB_C', 'power': '25', 'is_original': 'true'});
      expect(detail.descriptionKn, 'ಚಾರ್ಜರ್');
      expect(
        (detail.seller.name, detail.seller.localityName),
        ('Sri Ganesh Electricals', 'Koramangala'),
      );
      expect(detail.isService, isFalse);
    });

    test('keeps no MRP on a quote, nor one that isn’t a price', () {
      num? mrpOf(Map<String, Object?> price) =>
          offerDetailOf(offerDetailAnswer(changes: {'price': price})).mrpInr;
      expect(mrpOf({'type': 'QUOTE', 'mrp': 1999, 'freshness': 'FRESH'}), isNull);
      expect(mrpOf(fixedPrice(100, changes: {'mrp': 0})), isNull);
      expect(mrpOf(fixedPrice(100, changes: {'mrp': '150'})), isNull);
    });

    test('a class’s batches: days in the week’s order; one of another shape is left out', () {
      final batches = offerDetailOf(
        offerDetailAnswer(
          changes: {
            'batches': [
              {
                'days': ['FRI', 'MON', 'SOMEDAY'],
                'startTime': '18:00',
                'endTime': '19:30',
                'ageGroup': 'ADULTS',
                'level': 'BEGINNER',
                'note': 'Bring a mat',
              },
              {'days': <Object>[], 'startTime': '18:00', 'endTime': '19:00'},
              {
                'days': ['MON'],
                'startTime': '6 pm',
                'endTime': '19:00',
              },
              {
                'days': ['MON'],
                'startTime': '18:00',
                'endTime': '25:00',
              },
              'evenings',
            ],
          },
        ),
      ).batches;

      final batch = batches.single;
      expect(batch.days, [1, 5]);
      expect((batch.startTime, batch.endTime), ('18:00', '19:30'));
      expect((batch.ageGroup, batch.level, batch.note), ('ADULTS', 'BEGINNER', 'Bring a mat'));
    });

    test('a service says when its details were confirmed; an unknown freshness is no answer', () {
      OfferDetail serviceOf(Object? details) =>
          offerDetailOf(offerDetailAnswer(changes: {'serviceDetails': details}));
      final service = serviceOf({'confirmedAt': '2026-12-13T07:00:00Z', 'freshness': 'FRESH'});
      expect(service.isService, isTrue);
      expect(service.serviceDetails?.confirmedAt, '2026-12-13T07:00:00Z');
      expect(serviceOf({'confirmedAt': null, 'freshness': 'STALE'}).isService, isTrue);
      expect(serviceOf({'confirmedAt': null, 'freshness': 'WARM'}).isService, isFalse);
      expect(serviceOf('yes').isService, isFalse);
    });

    test('attributes, batches and texts may be missing; what it is and whose may not', () {
      final bare = offerDetailOf(
        offerDetailAnswer(changes: {'attributes': null, 'batches': null, 'description': ''}),
      );
      expect(bare.attributes, isEmpty);
      expect(bare.batches, isEmpty);
      expect(bare.description, isNull);

      final seller = offerDetailAnswer()['branch']! as Map<String, Object?>;
      for (final changes in [
        {'title': ''},
        {'categoryId': null},
        {'branch': null},
        {
          'branch': {...seller, 'id': ''},
        },
        {
          'branch': {...seller, 'slug': null},
        },
        {
          'branch': {...seller, 'name': 5},
        },
      ]) {
        expect(
          () => offerDetailOf(offerDetailAnswer(changes: changes)),
          throwsFormatException,
          reason: '$changes',
        );
      }
    });
  });

  group('a category’s labels', () {
    test('in its order, with units, and only the choices that have words', () {
      final category = offerCategoryOf(categoryAnswer());
      expect(category.name, 'Chargers and cables');
      expect(category.attributes.map((attribute) => attribute.key), [
        'socket',
        'power',
        'is_original',
      ]);
      expect(category.attributes[0].choices, {'USB_C': 'USB-C'});
      expect(category.attributes[1].unit, 'W');
    });

    test('an attribute of another shape is left out; a category without any list is refused', () {
      final category = offerCategoryOf(
        categoryAnswer(
          changes: {
            'attributes': [
              'power',
              {'key': 'a', 'label': 'A', 'dataType': 'COLOUR'},
              {'key': '', 'label': 'A', 'dataType': 'TEXT'},
              {'key': 'b', 'label': null, 'dataType': 'TEXT'},
              {'key': 'c', 'label': 'C', 'dataType': 'TEXT'},
            ],
          },
        ),
      );
      expect(category.attributes.single.key, 'c');
      expect(
        () => offerCategoryOf(categoryAnswer(changes: {'attributes': null})),
        throwsFormatException,
      );
      expect(() => offerCategoryOf(categoryAnswer(changes: {'name': ''})), throwsFormatException);
    });
  });
}
