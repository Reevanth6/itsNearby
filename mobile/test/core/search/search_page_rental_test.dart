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
}
