import 'dart:convert';

import '../location/location.dart';
import 'results_query.dart';
import 'search_values.dart';

// A search as plain JSON, for the results route's arguments and the screen's restored state
// (SRCH-06.1, ST-036 design §13): what Android keeps while it ends the app, and gives back.

/// Every field, null ones included, so reading it back can tell a field missing from one unset.
Map<String, Object?> resultsQueryToJson(ResultsQuery query) => {
  'text': query.text,
  'category': switch (query.category) {
    final category? => {'id': category.id, 'name': category.name},
    null => null,
  },
  'radiusKm': query.radiusKm,
  'filters': {
    'priceTypes': [for (final type in query.filters.priceTypes) type.apiName],
    'minPriceInr': query.filters.minPriceInr,
    'maxPriceInr': query.filters.maxPriceInr,
    'minRating': query.filters.minRating,
    'isVerifiedOnly': query.filters.isVerifiedOnly,
    'isOpenNowOnly': query.filters.isOpenNowOnly,
  },
  'sort': query.sort.apiName,
  'queryPlace': query.queryPlace,
  // Kept by Android while it ends the app: the point to 3 decimals, as a search sends it.
  'origin': switch (query.origin) {
    final origin? => GeoPoint.rounded(origin.lat, origin.lon).toJson(),
    null => null,
  },
};

/// The search [json] holds, or null when any part of it doesn't read (another app version's).
/// Route arguments come back from Android as `Map<Object?, Object?>`.
ResultsQuery? resultsQueryFromJson(Object? json) {
  if (json is! Map<Object?, Object?>) return null;
  final category = _categoryFrom(json['category']);
  final filters = _filtersFrom(json['filters']);
  final sort = byApiName(SearchSort.values, json['sort']);
  final originJson = json['origin'];
  final origin = GeoPoint.tryParse(originJson);
  final isOriginValid = originJson == null || origin != null;
  if (json
      case {
        'text': final String text,
        'radiusKm': final int? radiusKm,
        'queryPlace': final String? queryPlace,
      }
      when category.isValid && filters != null && sort != null && isOriginValid) {
    return ResultsQuery(
      text: text,
      category: category.value,
      radiusKm: radiusKm,
      filters: filters,
      sort: sort,
      queryPlace: queryPlace,
      origin: origin,
    );
  }
  return null;
}

/// The search saved as [text], or null when it isn't JSON or doesn't read. Nothing is reported: a
/// decode error quotes the text, which holds the search's words (ST-036 S-8).
ResultsQuery? resultsQueryFromJsonText(String text) {
  try {
    return resultsQueryFromJson(jsonDecode(text));
  } on FormatException {
    return null;
  }
}

({bool isValid, SearchCategory? value}) _categoryFrom(Object? json) => switch (json) {
  null => (isValid: true, value: null),
  {'id': final String id, 'name': final String name} => (
    isValid: true,
    value: SearchCategory(id: id, name: name),
  ),
  _ => (isValid: false, value: null),
};

SearchFilters? _filtersFrom(Object? json) {
  if (json case {
    'priceTypes': final List<Object?> priceTypeNames,
    'minPriceInr': final int? minPriceInr,
    'maxPriceInr': final int? maxPriceInr,
    'minRating': final int? minRating,
    'isVerifiedOnly': final bool isVerifiedOnly,
  }) {
    return SearchFilters(
      // A price type this version doesn't know is left out.
      priceTypes: [for (final name in priceTypeNames) ?byApiName(PriceType.values, name)],
      minPriceInr: minPriceInr,
      maxPriceInr: maxPriceInr,
      minRating: minRating,
      isVerifiedOnly: isVerifiedOnly,
      // Absent from a search an older version of the app saved.
      isOpenNowOnly: json['isOpenNowOnly'] == true,
    );
  }
  return null;
}
