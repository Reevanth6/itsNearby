import 'dart:convert';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/search/search_page.dart';

import '../../support/test_app.dart';

// API-20.1's answer, checked field by field (03 §4.7; ST-036 design §5), as the web's.

Map<String, Object?> _offer([Map<String, Object?> changes = const {}]) => {
  'resultKind': 'EXACT_OFFER',
  'offerId': 'offer-1',
  'branchId': 'branch-1',
  'title': 'Philips 9W LED bulb',
  'brand': 'Philips',
  'model': '9W',
  'locationType': 'STOREFRONT',
  'distanceKm': 1.24,
  'categories': [
    {'id': 'cat-1', 'name': 'Lighting'},
  ],
  'price': {
    'type': 'FIXED',
    'amount': 120,
    'confirmedAt': '2026-12-11T10:00:00Z',
    'freshness': 'FRESH',
  },
  'stock': {'status': 'IN_STOCK', 'confirmedAt': '2026-12-11T10:00:00Z', 'freshness': 'AGING'},
  'rating': {
    'platform': {'avg': 4.5, 'count': 12},
  },
  'isVerifiedProvider': true,
  'managementStatus': 'MANAGED',
  ...changes,
};

Map<String, Object?> _provider([Map<String, Object?> changes = const {}]) => {
  'resultKind': 'PROVIDER',
  'branchId': 'branch-2',
  'name': 'Sharma Electricals',
  'locationType': 'SERVICE_AREA_ONLY',
  'coversYourArea': true,
  'categories': <Object>[],
  'isVerifiedProvider': false,
  'managementStatus': 'UNMANAGED',
  ...changes,
};

Map<String, Object?> _potential([Map<String, Object?> changes = const {}]) => {
  'resultKind': 'POTENTIAL_SELLER',
  'branchId': 'branch-3',
  'name': 'Corner Store',
  'locationType': 'STOREFRONT',
  'distanceKm': 0.4,
  'categories': <Object>[],
  'disclaimer': 'Product availability not confirmed',
  'isVerifiedProvider': false,
  'managementStatus': 'NEVER_MANAGED',
  ...changes,
};

Map<String, Object?> _answer({
  List<Object?>? results,
  Map<String, Object?> changes = const {},
  Map<String, Object?> location = const {'radiusKm': 5},
  Map<String, Object?> query = const {'raw': 'bulb'},
}) => {
  'query': query,
  'location': location,
  'results': results ?? [_offer()],
  'nextCursor': 'cursor-2',
  'notices': <Object>[],
  ...changes,
};

void main() {
  test('reads every kind, with the notices, the place and "Did you mean" (03 §4.7)', () {
    final page = searchPageOf(
      _answer(
        results: [_offer(), _provider(), _potential()],
        changes: {
          'notices': ['RADIUS_EXPANDED', 'THIRD_PARTY_UNAVAILABLE', 'SOMETHING_NEW'],
        },
        location: {'radiusKm': 10, 'radiusExpandedFromKm': 5},
        query: {
          'interpretedLocation': {'name': 'Jayanagar'},
          'didYouMean': {'kind': 'CATEGORY', 'id': 'cat-9', 'name': 'Plumbing'},
        },
      ),
    )!;

    expect(page.radiusKm, 10);
    expect(page.radiusExpandedFromKm, 5);
    expect(page.placeFromQuery, 'Jayanagar');
    expect(
      page.didYouMean,
      isA<DidYouMean>().having((d) => d.kind, 'kind', DidYouMeanKind.category),
    );
    expect(page.didYouMean!.id, 'cat-9');
    expect(page.didYouMean!.name, 'Plumbing');
    expect(page.nextCursor, 'cursor-2');
    // An unknown notice is left out: the API may add one.
    expect(page.notices, [SearchNotice.radiusExpanded, SearchNotice.thirdPartyUnavailable]);
    expect(page.cards.map((card) => card.key), [
      'EXACT_OFFER:offer-1',
      'PROVIDER:branch-2',
      'POTENTIAL_SELLER:branch-3',
    ]);

    final offer = page.cards[0];
    expect(offer.kind, ResultKind.exactOffer);
    expect(offer.title, 'Philips 9W LED bulb');
    expect(offer.brand, 'Philips');
    expect(offer.model, '9W');
    expect(offer.branchId, 'branch-1');
    expect(offer.distanceKm, 1.24);
    expect(offer.isLocationApproximate, isFalse);
    expect(offer.coversYourArea, isFalse);
    expect(offer.categories.single.name, 'Lighting');
    expect(offer.categories.single.id, 'cat-1');
    expect(offer.price!.type, PriceType.fixed);
    expect(offer.price!.amountInr, 120);
    expect(offer.price!.confirmedAt, '2026-12-11T10:00:00Z');
    expect(offer.price!.freshness, Freshness.fresh);
    expect(offer.stock!.status, StockStatus.inStock);
    expect(offer.stock!.freshness, Freshness.aging);
    expect(offer.stock!.confirmedAt, '2026-12-11T10:00:00Z');
    expect(offer.rating!.average, 4.5);
    expect(offer.rating!.count, 12);
    expect(offer.isVerifiedProvider, isTrue);
    expect(offer.isManaged, isTrue);

    final provider = page.cards[1];
    expect(provider.title, 'Sharma Electricals');
    expect(provider.coversYourArea, isTrue);
    expect(provider.distanceKm, isNull);
    expect(provider.isManaged, isFalse);
    expect(provider.price, isNull);
    expect(provider.rating, isNull);

    expect(page.cards[2].disclaimer, 'Product availability not confirmed');
  });

  test('reads the other words the results are for, beside the typed ones (DEC-110)', () {
    OtherWords? otherWordsOf(Map<String, Object?> query) =>
        searchPageOf(_answer(query: query))!.otherWords;

    final words = otherWordsOf({'raw': 'carpentar', 'searchedFor': 'carpenter'})!;
    expect((words.typed, words.shown), ('carpentar', 'carpenter'));
    expect(otherWordsOf({'raw': 'carpenter'}), isNull);
    expect(otherWordsOf({'raw': 'carpenter', 'searchedFor': ''}), isNull);
    expect(otherWordsOf({'raw': 'carpenter', 'searchedFor': 7}), isNull);
    expect(otherWordsOf({'searchedFor': 'carpenter'}), isNull);
  });

  test('an answer without a place, "Did you mean" or a wider radius has none', () {
    final page = searchPageOf(_answer(changes: {'nextCursor': null}))!;

    expect(page.placeFromQuery, isNull);
    expect(page.didYouMean, isNull);
    expect(page.radiusExpandedFromKm, isNull);
    expect(page.nextCursor, isNull);
    expect(searchPageOf(_answer(results: []))!.cards, isEmpty);
  });

  group('refuses an envelope of another shape, naming only the field (CS-17)', () {
    final cases = <String, Object?>{
      'body': ['not', 'an', 'object'],
      'results': _answer(changes: {'results': 'none'}),
      'nextCursor': _answer(changes: {'nextCursor': 7}),
      'notices': _answer(changes: {'notices': null}),
      'location.radiusKm': _answer(location: {'radiusKm': -1}),
      'location.radiusKm ': _answer(changes: {'location': null}),
      'location.radiusExpandedFromKm': _answer(
        location: {'radiusKm': 5, 'radiusExpandedFromKm': 'x'},
      ),
      'query': _answer(changes: {'query': 'bulb'}),
      'query.interpretedLocation': _answer(
        query: {
          'interpretedLocation': {'name': ''},
        },
      ),
      'query.interpretedLocation ': _answer(query: {'interpretedLocation': 'Jayanagar'}),
      'query.didYouMean': _answer(
        query: {
          'didYouMean': {'kind': 'BRAND', 'id': 'b', 'name': 'Philips'},
        },
      ),
      'query.didYouMean ': _answer(query: {'didYouMean': 'Plumbing'}),
    };
    for (final MapEntry(key: field, value: body) in cases.entries) {
      test(field.trim(), () {
        final reported = collectReportedErrors();

        expect(searchPageOf(body), isNull);
        expect(reported.single.exception.toString(), endsWith(field.trim()));
      });
    }

    test('a radius JSON reads as infinity', () {
      final reported = collectReportedErrors();
      final body = jsonDecode(
        '{"query":{},"location":{"radiusKm":1e400},"results":[],"nextCursor":null,"notices":[]}',
      );

      expect(searchPageOf(body), isNull);
      expect(reported, hasLength(1));
    });
  });

  group('leaves out a card of another shape, and keeps the others', () {
    final odd = <String, Object?>{
      'not an object': 'card',
      'an unknown kind': _offer({'resultKind': 'SPONSORED'}),
      'an offer without a title': _offer({'title': ''}),
      'an offer without an id': _offer({'offerId': null}),
      'a business without a name': _provider({'name': 7}),
      'no branch': _offer({'branchId': null}),
      'an unknown location type': _offer({'locationType': 'MOBILE'}),
      'a negative distance': _offer({'distanceKm': -0.1}),
      'coversYourArea not a flag': _provider({'coversYourArea': 'yes'}),
      'isLocationApproximate not a flag': _offer({'isLocationApproximate': 'yes'}),
      'categories not a list': _offer({'categories': 'Lighting'}),
      'a category without a name': _offer({
        'categories': [
          {'id': 'cat-1'},
        ],
      }),
      'a category that is not an object': _offer({
        'categories': ['Lighting'],
      }),
      'a price of an unknown type': _offer({
        'price': {'type': 'BARTER', 'amount': 1, 'freshness': 'FRESH'},
      }),
      'a fixed price without an amount': _offer({
        'price': {'type': 'FIXED', 'freshness': 'FRESH'},
      }),
      'a price confirmed at a number': _offer({
        'price': {'type': 'FIXED', 'amount': 1, 'confirmedAt': 5, 'freshness': 'FRESH'},
      }),
      'a price of unknown freshness': _offer({
        'price': {'type': 'FIXED', 'amount': 1, 'freshness': 'OLD'},
      }),
      'a price that is not an object': _offer({'price': 120}),
      'stock of an unknown status': _offer({
        'stock': {'status': 'PLENTY', 'freshness': 'FRESH'},
      }),
      'stock confirmed at a number': _offer({
        'stock': {'status': 'IN_STOCK', 'confirmedAt': 5, 'freshness': 'FRESH'},
      }),
      'stock of unknown freshness': _offer({
        'stock': {'status': 'IN_STOCK', 'freshness': 'OLD'},
      }),
      'stock that is not an object': _offer({'stock': 'IN_STOCK'}),
      'a rating above 5': _offer({
        'rating': {
          'platform': {'avg': 5.5, 'count': 3},
        },
      }),
      'a negative rating': _offer({
        'rating': {
          'platform': {'avg': -1, 'count': 3},
        },
      }),
      'a rating with no reviews': _offer({
        'rating': {
          'platform': {'avg': 4, 'count': 0},
        },
      }),
      'a rating of another shape': _offer({'rating': 4.5}),
      'no verified flag': _offer({'isVerifiedProvider': null}),
      'an unknown management status': _offer({'managementStatus': 'CLAIMED'}),
    };
    for (final MapEntry(key: name, value: card) in odd.entries) {
      test(name, () {
        final reported = collectReportedErrors();

        final page = searchPageOf(_answer(results: [card, _provider()]))!;

        expect(page.cards.map((card) => card.key), ['PROVIDER:branch-2']);
        expect(reported.single.exception.toString(), contains('left out'));
      });
    }

    test('an answer whose every card is odd is refused, never "no results"', () {
      final reported = collectReportedErrors();

      expect(
        searchPageOf(
          _answer(
            results: [
              _offer({'resultKind': 'AD'}),
            ],
          ),
        ),
        isNull,
      );
      expect(reported, hasLength(1));
    });
  });

  test("a potential seller's price, stock, brand and model are not shown (SRCH-05.1)", () {
    final reported = collectReportedErrors();
    final page = searchPageOf(
      _answer(
        results: [
          _potential({
            'brand': 'Philips',
            'model': '9W',
            'isLocationApproximate': true,
            'price': {'type': 'FIXED', 'amount': 99, 'freshness': 'FRESH'},
            'stock': {'status': 'IN_STOCK', 'freshness': 'FRESH'},
            'rating': {
              'platform': {'avg': 3, 'count': 2},
            },
            'isVerifiedProvider': true,
          }),
        ],
      ),
    )!;

    final card = page.cards.single;
    expect([card.price, card.stock, card.brand, card.model], everyElement(isNull));
    // The rest stays.
    expect(card.title, 'Corner Store');
    expect(card.distanceKm, 0.4);
    expect(card.isLocationApproximate, isTrue);
    expect(card.disclaimer, 'Product availability not confirmed');
    expect(card.rating!.count, 2);
    expect(card.isVerifiedProvider, isTrue);
    expect(card.isManaged, isFalse);
    expect(card.branchId, 'branch-3');
    expect(card.kind, ResultKind.potentialSeller);
    expect(card.categories, isEmpty);
    expect(card.coversYourArea, isFalse);
    expect(reported.single.exception.toString(), contains('offer details'));
  });

  test("a service-area provider's distance is not shown (LOC-05.1)", () {
    final reported = collectReportedErrors();

    final card = searchPageOf(
      _answer(
        results: [
          _provider({'distanceKm': 2.5, 'isLocationApproximate': true}),
        ],
      ),
    )!.cards.single;

    expect(card.distanceKm, isNull);
    // No distance, so none is said to be approximate (ST-051 UX §12).
    expect(card.isLocationApproximate, isFalse);
    expect(card.coversYourArea, isTrue);
    expect(reported.single.exception.toString(), contains('distance'));
  });

  test('a distance to a point found from an address is approximate (01 §4.4)', () {
    final card = searchPageOf(
      _answer(
        results: [
          _offer({'isLocationApproximate': true}),
        ],
      ),
    )!.cards.single;

    expect(card.distanceKm, 1.24);
    expect(card.isLocationApproximate, isTrue);
  });

  test('a quote never shows a figure, whatever came with it (01 §5.2)', () {
    final card = searchPageOf(
      _answer(
        results: [
          _offer({
            'price': {'type': 'QUOTE', 'amount': 500, 'freshness': 'STALE'},
          }),
        ],
      ),
    )!.cards.single;

    expect(card.price!.type, PriceType.quote);
    expect(card.price!.amountInr, isNull);
    expect(card.price!.confirmedAt, isNull);
  });

  test('empty texts read as absent', () {
    final card = searchPageOf(
      _answer(
        results: [
          _offer({'brand': '', 'model': null}),
        ],
      ),
    )!.cards.single;

    expect(card.brand, isNull);
    expect(card.model, isNull);
    expect(card.disclaimer, isNull);
  });
}
