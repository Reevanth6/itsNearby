import 'dart:convert';

import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/location/location.dart';
import 'package:itsnearby/core/search/results_query.dart';
import 'package:itsnearby/core/search/results_query_json.dart';
import 'package:itsnearby/core/search/search_values.dart';

import '../../support/test_app.dart';

// The results route's arguments and the screen's restored search (SRCH-06.1, ST-036 design §13):
// what Android keeps while it ends the app reads back as the same search, or not at all.

const _everything = ResultsQuery(
  text: 'bulb',
  category: SearchCategory(id: 'cat-2', name: 'Bulbs'),
  radiusKm: 10,
  filters: SearchFilters(
    priceTypes: [PriceType.fixed, PriceType.hourly],
    minPriceInr: 100,
    maxPriceInr: 2500,
    minRating: 4,
    isVerifiedOnly: true,
    isOpenNowOnly: true,
  ),
  sort: SearchSort.distance,
  queryPlace: 'loc-1',
  origin: GeoPoint(12.935, 77.624),
);

/// [json] as Android gives it back: through the platform's message codec, maps untyped.
Object? _throughAndroid(Object? json) =>
    const StandardMessageCodec().decodeMessage(const StandardMessageCodec().encodeMessage(json));

/// The JSON of [_everything] with [key] set to [value].
Map<String, Object?> _with(String key, Object? value) => {
  ...resultsQueryToJson(_everything),
  key: value,
};

void main() {
  test('a search with every part reads back the same, through the codec and through JSON', () {
    final json = resultsQueryToJson(_everything);

    final read = resultsQueryFromJson(_throughAndroid(json))!;
    expect(read, _everything);
    expect(read.category!.name, 'Bulbs');
    expect(read.filters.priceTypes, [PriceType.fixed, PriceType.hourly]);
    expect(resultsQueryFromJson(jsonDecode(jsonEncode(json))), _everything);
  });

  test('a search saved before "Open now" was offered reads without it (ST-097)', () {
    final json = _with(
      'filters',
      {...resultsQueryToJson(_everything)['filters']! as Map<String, Object?>}
        ..remove('isOpenNowOnly'),
    );

    final filters = resultsQueryFromJson(json)!.filters;
    expect(filters, _everything.filters.withOpenNowOnly(isOn: false));
  });

  test('a search with nothing set reads back the same', () {
    const bare = ResultsQuery(text: '');

    expect(resultsQueryToJson(bare), containsPair('origin', null));
    expect(resultsQueryFromJson(_throughAndroid(resultsQueryToJson(bare))), bare);
  });

  test('the origin is kept to 3 decimals, as a search sends it (LOC-01.9)', () {
    const exact = ResultsQuery(text: 'bulb', origin: GeoPoint(12.93456, 77.62449));

    expect(resultsQueryToJson(exact)['origin'], {'lat': 12.935, 'lon': 77.624});
  });

  test('a price type this version does not know is left out', () {
    final json = _with('filters', {
      ...resultsQueryToJson(_everything)['filters']! as Map<String, Object?>,
      'priceTypes': ['FIXED', 'BARTER'],
    });

    expect(resultsQueryFromJson(json)!.filters.priceTypes, [PriceType.fixed]);
  });

  test('saved as text: read back; text that is not JSON reads as nothing, unreported (S-8)', () {
    final reported = collectReportedErrors();

    expect(resultsQueryFromJsonText(jsonEncode(resultsQueryToJson(_everything))), _everything);
    expect(resultsQueryFromJsonText('bulb near Koramangala'), isNull);
    expect(reported, isEmpty);
  });

  group("any part that doesn't read: nothing", () {
    for (final (name, json) in <(String, Object?)>[
      ('not a map', 'bulb'),
      ('no text', {...resultsQueryToJson(_everything)}..remove('text')),
      ('a radius in words', _with('radiusKm', 'ten')),
      ('a query place as a number', _with('queryPlace', 7)),
      ('a category without its name', _with('category', {'id': 'cat-2'})),
      ('filters missing a field', _with('filters', {'priceTypes': <Object>[]})),
      ('an order this version does not know', _with('sort', 'NEWEST')),
      ('an origin without its longitude', _with('origin', {'lat': 12.9})),
    ]) {
      test(name, () => expect(resultsQueryFromJson(json), isNull));
    }
  });
}
