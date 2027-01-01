import 'package:flutter/foundation.dart';

import '../location/location.dart';
import 'search_values.dart';

// What a search is on the phone (ST-036 design §3): the route carries it, every control makes a
// new one, and with the language and who asks it keys the screen's list.

/// LOC-03: the radius chip's choices; none chosen is Auto (the API's ladder).
const searchRadiiKm = [5, 10, 20, 50];

/// A category the search is filtered to, with its name for the header.
class SearchCategory {
  const SearchCategory({required this.id, required this.name});

  final String id;
  final String name;

  /// By id only: the name is for the header, and the same category is the same search.
  @override
  bool operator ==(Object other) => other is SearchCategory && other.id == id;

  @override
  int get hashCode => id.hashCode;
}

/// SRCH-08: the minimum ratings offered; none is any rating.
const searchMinRatings = [3, 4];

/// 01 §3.5: a price filter is whole rupees from 0 to 1 crore.
const maxPriceFilterInr = 10000000;

/// The `queryPlace` value that keeps the place the words name from being the origin
/// (DEC-026 item 4).
const queryPlaceOff = 'OFF';

/// The order of the list (API-20.1 `sort`); relevance is the API's default and isn't sent.
enum SearchSort with ApiNamed {
  relevance('RELEVANCE'),
  distance('DISTANCE'),
  priceLow('PRICE_LOW');

  const SearchSort(this.apiName);

  @override
  final String apiName;
}

/// The filters of 01 §3.5 the phone offers (ST-036 design §11; Open now: DEC-121). In stock only,
/// Live status and Result type are not offered (DEC-026 items 5 and 8).
class SearchFilters {
  const SearchFilters({
    this.priceTypes = const [],
    this.minPriceInr,
    this.maxPriceInr,
    this.minRating,
    this.isVerifiedOnly = false,
    this.isOpenNowOnly = false,
  });

  static const none = SearchFilters();

  /// In the API's order; empty means any.
  final List<PriceType> priceTypes;
  final int? minPriceInr;
  final int? maxPriceInr;

  /// One of [searchMinRatings], or null for any.
  final int? minRating;
  final bool isVerifiedOnly;

  /// Open at this moment: a business whose hours aren't known is left out.
  final bool isOpenNowOnly;

  /// These filters without one price type (01 §3.5: each active filter can be removed).
  SearchFilters withoutPriceType(PriceType removed) =>
      _with(priceTypes: [...priceTypes.where((type) => type != removed)]);

  SearchFilters withoutPriceRange() => _with(minPriceInr: () => null, maxPriceInr: () => null);

  SearchFilters withoutMinRating() => _with(minRating: () => null);

  SearchFilters withVerifiedOnly({required bool isOn}) => _with(isVerifiedOnly: isOn);

  SearchFilters withOpenNowOnly({required bool isOn}) => _with(isOpenNowOnly: isOn);

  SearchFilters _with({
    List<PriceType>? priceTypes,
    int? Function()? minPriceInr,
    int? Function()? maxPriceInr,
    int? Function()? minRating,
    bool? isVerifiedOnly,
    bool? isOpenNowOnly,
  }) => SearchFilters(
    priceTypes: priceTypes ?? this.priceTypes,
    minPriceInr: minPriceInr == null ? this.minPriceInr : minPriceInr(),
    maxPriceInr: maxPriceInr == null ? this.maxPriceInr : maxPriceInr(),
    minRating: minRating == null ? this.minRating : minRating(),
    isVerifiedOnly: isVerifiedOnly ?? this.isVerifiedOnly,
    isOpenNowOnly: isOpenNowOnly ?? this.isOpenNowOnly,
  );

  /// Whether the API would take this price range: whole rupees up to 1 crore, the lower first.
  bool get hasValidPrice {
    bool isInRange(int? priceInr) =>
        priceInr == null || (priceInr >= 0 && priceInr <= maxPriceFilterInr);
    final min = minPriceInr;
    final max = maxPriceInr;
    return isInRange(min) && isInRange(max) && (min == null || max == null || min <= max);
  }

  @override
  bool operator ==(Object other) =>
      other is SearchFilters &&
      listEquals(other.priceTypes, priceTypes) &&
      other.minPriceInr == minPriceInr &&
      other.maxPriceInr == maxPriceInr &&
      other.minRating == minRating &&
      other.isVerifiedOnly == isVerifiedOnly &&
      other.isOpenNowOnly == isOpenNowOnly;

  @override
  int get hashCode => Object.hash(
    Object.hashAll(priceTypes),
    minPriceInr,
    maxPriceInr,
    minRating,
    isVerifiedOnly,
    isOpenNowOnly,
  );
}

/// A search: its text (empty for a category's results), its category, the radius chosen (null for
/// Auto), its filters and sort, the choice about the place its words name, and the origin sent
/// (null only when the text may name a place, design §2).
class ResultsQuery {
  const ResultsQuery({
    required this.text,
    this.category,
    this.radiusKm,
    this.filters = SearchFilters.none,
    this.sort = SearchSort.relevance,
    this.queryPlace,
    this.origin,
  });

  final String text;
  final SearchCategory? category;
  final int? radiusKm;
  final SearchFilters filters;
  final SearchSort sort;

  /// [queryPlaceOff], or the id of the locality "Did you mean" offered for these words; null for
  /// the API's own choice. It belongs to the words: a search without words never sends it.
  final String? queryPlace;
  final GeoPoint? origin;

  /// The same search from another radius (LOC-03.1: a chosen radius disables the ladder).
  ResultsQuery withRadius(int? radiusKm) => _with(radiusKm: () => radiusKm);

  /// The same search from another origin.
  ResultsQuery withOrigin(GeoPoint origin) => _with(origin: () => origin);

  /// The same search with other filters and order (01 §3.5).
  ResultsQuery withFilters(SearchFilters filters, SearchSort sort) =>
      _with(filters: filters, sort: sort);

  /// The same words with the choice about the place they name ([queryPlaceOff] or an offered id).
  ResultsQuery withQueryPlace(String queryPlace) => _with(queryPlace: () => queryPlace);

  /// A category "Did you mean" offered: its results from the same origin and radius, with no
  /// words and no filters (SRCH-03.2, DEC-026 item 12).
  ResultsQuery forOfferedCategory(SearchCategory category) =>
      ResultsQuery(text: '', category: category, radiusKm: radiusKm, origin: origin);

  ResultsQuery _with({
    int? Function()? radiusKm,
    SearchFilters? filters,
    SearchSort? sort,
    String? Function()? queryPlace,
    GeoPoint? Function()? origin,
  }) => ResultsQuery(
    text: text,
    category: category,
    radiusKm: radiusKm == null ? this.radiusKm : radiusKm(),
    filters: filters ?? this.filters,
    sort: sort ?? this.sort,
    queryPlace: queryPlace == null ? this.queryPlace : queryPlace(),
    origin: origin == null ? this.origin : origin(),
  );

  @override
  bool operator ==(Object other) =>
      other is ResultsQuery &&
      other.text == text &&
      other.category == category &&
      other.radiusKm == radiusKm &&
      other.filters == filters &&
      other.sort == sort &&
      other.queryPlace == queryPlace &&
      other.origin == origin;

  @override
  int get hashCode => Object.hash(text, category, radiusKm, filters, sort, queryPlace, origin);
}

/// The list's key: the search, the language its names come in, and who asks (null for a guest), so
/// another user never sees the previous one's list (design §6).
class SearchKey {
  const SearchKey({required this.query, required this.languageCode, required this.userId});

  final ResultsQuery query;
  final String languageCode;
  final String? userId;

  @override
  bool operator ==(Object other) =>
      other is SearchKey &&
      other.query == query &&
      other.languageCode == languageCode &&
      other.userId == userId;

  @override
  int get hashCode => Object.hash(query, languageCode, userId);
}
