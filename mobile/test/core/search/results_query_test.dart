import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/location/location.dart';
import 'package:itsnearby/core/search/results_query.dart';
import 'package:itsnearby/core/search/search_values.dart';

// What a search is on the phone (ST-036 design §3, §11): each choice is its own search.

const _koramangala = GeoPoint(12.935, 77.624);
const _query = ResultsQuery(text: 'tap repair', radiusKm: 10, origin: _koramangala);
const _filters = SearchFilters(
  priceTypes: [PriceType.fixed],
  minPriceInr: 100,
  maxPriceInr: 500,
  minRating: 4,
  isVerifiedOnly: true,
);

void main() {
  test('a category is the same search whatever its name is in (DEC-011)', () {
    const english = SearchCategory(id: 'cat-7', name: 'Plumbing');
    const kannada = SearchCategory(id: 'cat-7', name: 'ಪ್ಲಂಬಿಂಗ್');
    const other = SearchCategory(id: 'cat-8', name: 'Plumbing');

    expect(english, kannada);
    expect(english.hashCode, kannada.hashCode);
    expect(english, isNot(other));
  });

  test('filters are equal only when every filter is (01 §3.5)', () {
    const same = SearchFilters(
      priceTypes: [PriceType.fixed],
      minPriceInr: 100,
      maxPriceInr: 500,
      minRating: 4,
      isVerifiedOnly: true,
    );

    expect(_filters, same);
    expect(_filters.hashCode, same.hashCode);
    for (final other in const [
      SearchFilters(minPriceInr: 100, maxPriceInr: 500, minRating: 4, isVerifiedOnly: true),
      SearchFilters(
        priceTypes: [PriceType.fixed, PriceType.hourly],
        minPriceInr: 100,
        maxPriceInr: 500,
        minRating: 4,
        isVerifiedOnly: true,
      ),
      SearchFilters(
        priceTypes: [PriceType.fixed],
        maxPriceInr: 500,
        minRating: 4,
        isVerifiedOnly: true,
      ),
      SearchFilters(
        priceTypes: [PriceType.fixed],
        minPriceInr: 100,
        minRating: 4,
        isVerifiedOnly: true,
      ),
      SearchFilters(
        priceTypes: [PriceType.fixed],
        minPriceInr: 100,
        maxPriceInr: 500,
        isVerifiedOnly: true,
      ),
      SearchFilters(
        priceTypes: [PriceType.fixed],
        minPriceInr: 100,
        maxPriceInr: 500,
        minRating: 4,
      ),
    ]) {
      expect(_filters, isNot(other));
    }
  });

  test('a price range is whole rupees up to 1 crore, the lower first (01 §3.5)', () {
    expect(SearchFilters.none.hasValidPrice, isTrue);
    expect(
      const SearchFilters(minPriceInr: 0, maxPriceInr: maxPriceFilterInr).hasValidPrice,
      isTrue,
    );
    expect(const SearchFilters(minPriceInr: 500, maxPriceInr: 500).hasValidPrice, isTrue);
    expect(const SearchFilters(minPriceInr: 500).hasValidPrice, isTrue);

    expect(const SearchFilters(minPriceInr: 501, maxPriceInr: 500).hasValidPrice, isFalse);
    expect(const SearchFilters(maxPriceInr: maxPriceFilterInr + 1).hasValidPrice, isFalse);
    expect(const SearchFilters(minPriceInr: -1).hasValidPrice, isFalse);
  });

  test('each change keeps the rest of the search, and is another search', () {
    final filtered = _query.withFilters(_filters, SearchSort.distance);
    final placeOff = filtered.withQueryPlace(queryPlaceOff);
    final widened = placeOff.withRadius(null);
    const jayanagar = GeoPoint(12.925, 77.593);
    final moved = widened.withOrigin(jayanagar);

    expect(
      [filtered.filters, filtered.sort, filtered.radiusKm],
      [_filters, SearchSort.distance, 10],
    );
    expect(
      [placeOff.queryPlace, placeOff.filters, placeOff.sort],
      [queryPlaceOff, _filters, SearchSort.distance],
    );
    expect(
      [widened.radiusKm, widened.queryPlace, widened.filters],
      [null, queryPlaceOff, _filters],
    );
    expect(
      [moved.origin, moved.radiusKm, moved.queryPlace, moved.text],
      [jayanagar, null, queryPlaceOff, 'tap repair'],
    );
    expect({_query, filtered, placeOff, widened, moved}, hasLength(5));
    expect(_query.withFilters(SearchFilters.none, SearchSort.relevance), _query);
  });

  test("an offered category is that category's results from the same place, with no words or "
      'filters (SRCH-03.2, DEC-026 item 12)', () {
    const plumbing = SearchCategory(id: 'cat-7', name: 'Plumbing');
    final offered = _query
        .withFilters(_filters, SearchSort.distance)
        .withQueryPlace(queryPlaceOff)
        .forOfferedCategory(plumbing);

    expect(
      offered,
      const ResultsQuery(text: '', category: plumbing, radiusKm: 10, origin: _koramangala),
    );
  });
}
