import 'package:flutter/widgets.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/search/results_query.dart';
import 'package:itsnearby/core/search/search_values.dart';
import 'package:itsnearby/features/customer/results/active_filters.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';

final _en = lookupAppLocalizations(const Locale('en'));
final _kn = lookupAppLocalizations(const Locale('kn'));

void main() {
  test('a price filter reads as a range, a lower or a higher price, in rupees (01 §3.5)', () {
    expect(
      priceRangeText(_en, const SearchFilters(minPriceInr: 100000, maxPriceInr: 250000)),
      '₹1,00,000 to ₹2,50,000',
    );
    expect(priceRangeText(_en, const SearchFilters(minPriceInr: 100)), '₹100 or more');
    expect(priceRangeText(_en, const SearchFilters(maxPriceInr: 2500)), 'Up to ₹2,500');
    expect(priceRangeText(_kn, const SearchFilters(maxPriceInr: 2500)), '₹2,500 ವರೆಗೆ');
    expect(priceRangeText(_en, SearchFilters.none), isNull);
  });

  test('no chips for a search without filters, or for the category of its results', () {
    const query = ResultsQuery(
      text: '',
      category: SearchCategory(id: 'cat-7', name: 'Plumbing'),
    );

    expect(activeFilters(_en, query), isEmpty);
  });

  test('the distance chosen has a chip; what a quick choice shows has none (ST-097)', () {
    const query = ResultsQuery(
      text: 'tap',
      radiusKm: 10,
      sort: SearchSort.distance,
      filters: SearchFilters(isOpenNowOnly: true, isVerifiedOnly: true),
    );

    final active = activeFilters(_en, query).single;

    expect(active.label, 'Within 10 km');
    expect(active.without, query.withRadius(null));
  });

  test('"Filters" counts each kind of filter once, and the order (ST-097)', () {
    const none = ResultsQuery(text: 'tap');
    expect(filtersOnCount(none), 0);
    for (final (query, count) in [
      (none.withRadius(5), 1),
      (none.withFilters(SearchFilters.none, SearchSort.priceLow), 1),
      for (final (filters, count) in const [
        (SearchFilters(priceTypes: [PriceType.fixed, PriceType.hourly]), 1),
        (SearchFilters(minPriceInr: 1), 1),
        (SearchFilters(maxPriceInr: 9), 1),
        (SearchFilters(minPriceInr: 1, maxPriceInr: 9), 1),
        (SearchFilters(minRating: 4), 1),
        (SearchFilters(isVerifiedOnly: true), 1),
        (SearchFilters(isOpenNowOnly: true), 1),
        (SearchFilters(minRating: 4, isOpenNowOnly: true), 2),
      ])
        (none.withFilters(filters, SearchSort.relevance), count),
    ]) {
      expect(filtersOnCount(query), count);
    }
  });

  test('every sort and price type has a name in English and Kannada (D013)', () {
    for (final strings in [_en, _kn]) {
      final names = [
        for (final sort in SearchSort.values) sortName(strings, sort),
        for (final type in PriceType.values) priceTypeName(strings, type),
      ];
      expect(names.toSet(), hasLength(SearchSort.values.length + PriceType.values.length));
    }
  });
}
