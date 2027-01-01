import '../../../core/search/results_query.dart';
import '../../../core/search/search_values.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../offers/fact_text.dart';

/// An active filter and the search without it (01 §3.5).
typedef ActiveFilter = ({String label, ResultsQuery without});

String sortName(AppLocalizations strings, SearchSort sort) => switch (sort) {
  SearchSort.relevance => strings.resultsSortRelevance,
  SearchSort.distance => strings.resultsSortDistance,
  SearchSort.priceLow => strings.resultsSortPriceLow,
};

String priceTypeName(AppLocalizations strings, PriceType type) => switch (type) {
  PriceType.fixed => strings.resultsPriceTypeFixed,
  PriceType.startingAt => strings.resultsPriceTypeStartingAt,
  PriceType.hourly => strings.resultsPriceTypeHourly,
  PriceType.quote => strings.resultsPriceTypeQuote,
};

/// "₹100 to ₹2,500", "₹100 or more", "Up to ₹2,500", or null with no price filter.
String? priceRangeText(AppLocalizations strings, SearchFilters filters) =>
    switch ((filters.minPriceInr, filters.maxPriceInr)) {
      (final min?, final max?) => strings.resultsPriceBetween(rupees(min), rupees(max)),
      (final min?, null) => strings.resultsPriceFrom(rupees(min)),
      (null, final max?) => strings.resultsPriceTo(rupees(max)),
      (null, null) => null,
    };

/// How many filters are on, for the "Filters" button (ST-097): a sort other than relevance is one,
/// as on the web.
int filtersOnCount(ResultsQuery query) {
  final filters = query.filters;
  return [
    query.radiusKm != null,
    query.sort != SearchSort.relevance,
    filters.priceTypes.isNotEmpty,
    filters.minPriceInr != null || filters.maxPriceInr != null,
    filters.minRating != null,
    filters.isVerifiedOnly,
    filters.isOpenNowOnly,
  ].where((isOn) => isOn).length;
}

/// Each active filter of [query] with one tap to remove it, in the sheet's order (ST-036 design
/// §11). The order, Open now and Verified aren't here: their quick choice shows them and takes them
/// off (ST-097). A category's results don't offer their category: without it nothing is left to
/// search.
List<ActiveFilter> activeFilters(AppLocalizations strings, ResultsQuery query) {
  final filters = query.filters;
  ResultsQuery without(SearchFilters remaining) => query.withFilters(remaining, query.sort);
  final priceRange = priceRangeText(strings, filters);
  final radiusKm = query.radiusKm;
  final minRating = filters.minRating;
  return [
    if (radiusKm != null) (label: strings.resultsWithin(radiusKm), without: query.withRadius(null)),
    for (final type in filters.priceTypes)
      (label: priceTypeName(strings, type), without: without(filters.withoutPriceType(type))),
    if (priceRange != null) (label: priceRange, without: without(filters.withoutPriceRange())),
    if (minRating != null)
      (label: strings.resultsRatingMin(minRating), without: without(filters.withoutMinRating())),
  ];
}
