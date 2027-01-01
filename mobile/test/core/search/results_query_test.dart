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
  isOpenNowOnly: true,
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
    SearchFilters filters({
      List<PriceType> priceTypes = const [PriceType.fixed],
      int? minPriceInr = 100,
      int? maxPriceInr = 500,
      int? minRating = 4,
      bool isVerifiedOnly = true,
      bool isOpenNowOnly = true,
    }) => SearchFilters(
      priceTypes: priceTypes,
      minPriceInr: minPriceInr,
      maxPriceInr: maxPriceInr,
      minRating: minRating,
      isVerifiedOnly: isVerifiedOnly,
      isOpenNowOnly: isOpenNowOnly,
    );

    expect(_filters, filters());
    expect(_filters.hashCode, filters().hashCode);
    for (final other in [
      filters(priceTypes: const []),
      filters(priceTypes: const [PriceType.fixed, PriceType.hourly]),
      filters(minPriceInr: null),
      filters(maxPriceInr: null),
      filters(minRating: null),
      filters(isVerifiedOnly: false),
      filters(isOpenNowOnly: false),
    ]) {
      expect(_filters, isNot(other));
    }
  });

  test('each filter goes on or off alone (01 §3.5)', () {
    expect(
      _filters.withoutPriceType(PriceType.fixed),
      const SearchFilters(
        minPriceInr: 100,
        maxPriceInr: 500,
        minRating: 4,
        isVerifiedOnly: true,
        isOpenNowOnly: true,
      ),
    );
    expect(
      _filters.withoutPriceRange(),
      const SearchFilters(
        priceTypes: [PriceType.fixed],
        minRating: 4,
        isVerifiedOnly: true,
        isOpenNowOnly: true,
      ),
    );
    expect(
      _filters.withoutMinRating(),
      const SearchFilters(
        priceTypes: [PriceType.fixed],
        minPriceInr: 100,
        maxPriceInr: 500,
        isVerifiedOnly: true,
        isOpenNowOnly: true,
      ),
    );
    expect(
      SearchFilters.none.withVerifiedOnly(isOn: true),
      const SearchFilters(isVerifiedOnly: true),
    );
    expect(
      SearchFilters.none.withOpenNowOnly(isOn: true),
      const SearchFilters(isOpenNowOnly: true),
    );
    final neither = _filters.withVerifiedOnly(isOn: false).withOpenNowOnly(isOn: false);
    expect([neither.isVerifiedOnly, neither.isOpenNowOnly, neither.minRating], [false, false, 4]);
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
