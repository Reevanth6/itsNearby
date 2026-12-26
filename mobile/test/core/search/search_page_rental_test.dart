import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/search/search_page.dart';

void main() {
  test('says whether a home or something else is asked for on rent (RENT-09, ST-113)', () {
    RentalSearch? rentalOf(Map<String, Object?> query) => searchPageOf({
      'query': query,
      'location': {'radiusKm': 5},
      'results': <Object>[],
      'nextCursor': null,
      'notices': <Object>[],
    })!.rental;
    const category = {
      'interpretedCategory': {'id': 'cat-1', 'name': 'Self-drive rentals', 'confidence': 1},
    };

    expect(rentalOf({'rental': 'HOME', ...category}), isNotNull);
    expect(rentalOf({'rental': 'HOME', ...category})!.category, isNull);
    expect(rentalOf({'rental': 'ITEM', ...category})!.category, 'Self-drive rentals');
    // Nothing to say, or no words for it: a search like any other.
    expect(rentalOf(const {}), isNull);
    expect(rentalOf({'rental': 'BOAT', ...category}), isNull);
    expect(rentalOf({'rental': 'ITEM', 'interpretedCategory': null}), isNull);
    expect(
      rentalOf({
        'rental': 'ITEM',
        'interpretedCategory': {'name': ''},
      }),
      isNull,
    );
  });

  test('a place to stay is known by the API alone, on every kind of card (ST-114)', () {
    bool isStayOf(Map<String, Object?> changes) => searchPageOf({
      'query': <String, Object?>{},
      'location': {'radiusKm': 5},
      'results': [
        {
          'resultKind': 'PROVIDER',
          'name': 'Lakshmi Ladies PG',
          'branchId': 'branch-1',
          'locationType': 'SERVICE_AREA_ONLY',
          'coversYourArea': true,
          'categories': <Object>[],
          'isVerifiedProvider': true,
          'managementStatus': 'MANAGED',
          ...changes,
        },
      ],
      'nextCursor': null,
      'notices': <Object>[],
    })!.cards.single.isStay;

    expect(isStayOf({}), isFalse);
    expect(isStayOf({'isStay': true}), isTrue);
    expect(isStayOf({'isStay': 'yes'}), isFalse);
    // Also on a potential seller's, whose price is taken off (SRCH-05.1).
    const price = {'type': 'FIXED', 'amount': 8500, 'freshness': 'FRESH'};
    expect(isStayOf({'isStay': true, 'resultKind': 'POTENTIAL_SELLER', 'price': price}), isTrue);
  });
}
