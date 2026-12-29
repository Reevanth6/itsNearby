import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../api_client.dart';
import '../error_reporting.dart';
import 'location.dart';

/// API-20.7 (DEC-014): the API refuses a longer search text.
const maxLocalityQueryLength = 60;

/// A locality search: equal searches share one request.
typedef LocalityQuery = ({String text, String languageCode});

/// GET /v1/localities (API-20.7): Bengaluru localities matching the text, best first.
/// Auto-disposed: a search the user typed past is dropped, and its request cancelled (CS-42).
final localitiesProvider = FutureProvider.autoDispose.family<List<Locality>, LocalityQuery>((
  ref,
  query,
) async {
  final cancelToken = CancelToken();
  ref.onDispose(cancelToken.cancel);
  final response = await ref
      .watch(dioProvider)
      .get<Map<String, dynamic>>(
        '/v1/localities',
        queryParameters: {'q': query.text, 'lang': query.languageCode},
        cancelToken: cancelToken,
      );
  return itemsOf(response, Locality.fromJson);
});

/// API-20.8: which locality a rounded fix is in, and whether it is inside Bengaluru (LOC-01.6);
/// both null when the lookup failed and the region is unknown. Outside it, the nearest area that is
/// served, when one is near enough (ST-119).
typedef ReverseGeocoded = ({
  String? localityId,
  bool? isInServiceRegion,
  ServedArea? nearestServedArea,
});

Future<ReverseGeocoded> reverseGeocode(
  Dio dio,
  GeoPoint point,
  String languageCode, {
  CancelToken? cancelToken,
}) async {
  final response = await dio.get<Map<String, dynamic>>(
    '/v1/geocode/reverse',
    queryParameters: {'lat': point.lat, 'lon': point.lon, 'lang': languageCode},
    cancelToken: cancelToken,
  );
  return _reverseGeocodedOf(response.data);
}

/// An empty answer or any other JSON object throws; the caller treats it as a failed lookup
/// (CS-17), as the web does. A non-empty body that isn't an object fails earlier, in Dio, as a
/// `DioException`.
ReverseGeocoded _reverseGeocodedOf(Map<String, dynamic>? answer) => switch (answer) {
  {
    'localityId': final String? localityId,
    'localityName': String? _,
    'isInServiceRegion': final bool isInServiceRegion,
  } =>
    (
      localityId: localityId,
      isInServiceRegion: isInServiceRegion,
      nearestServedArea: _servedAreaOf(answer['nearestServedArea']),
    ),
  _ => throw FormatException('Not a reverse geocode answer', answer),
};

/// Null when none is near enough, and from the API of the release before, which has no such field.
ServedArea? _servedAreaOf(Object? area) => area == null
    ? null
    : ServedArea.tryParse(area) ?? (throw FormatException('Not a served area', area));

/// GET /v1/geocode/approximate-area (LOC-01.7, owner DEC-016): the area the phone's IP address is
/// in, asked only while the user has chosen nothing, and never kept. Null when the IP is outside
/// Bengaluru or unknown, or the lookup failed: the chip then asks for an area. Auto-disposed: once
/// a choice replaces it nothing watches it, and its request is cancelled (CS-41).
final approximateAreaProvider = FutureProvider.autoDispose.family<ApproximateArea?, String>((
  ref,
  languageCode,
) async {
  final cancelToken = CancelToken();
  ref.onDispose(cancelToken.cancel);
  try {
    final response = await ref
        .watch(dioProvider)
        .get<Map<String, dynamic>>(
          '/v1/geocode/approximate-area',
          queryParameters: {'lang': languageCode},
          cancelToken: cancelToken,
        );
    return _approximateAreaOf(response.data);
  } on DioException {
    // Offline, cancelled, or the API failed: the API has its own telemetry.
    return null;
  } on Object catch (error, stack) {
    reportError(error, stack, 'while reading the approximate area');
    return null;
  }
});

ApproximateArea? _approximateAreaOf(Map<String, dynamic>? answer) => switch (answer) {
  // No locality: the IP isn't in Bengaluru, or isn't known.
  {'locality': null} => null,
  {'locality': final Map<String, dynamic> locality, 'attribution': final String? attribution} =>
    ApproximateArea(locality: Locality.fromJson(locality), attribution: attribution),
  // Any other shape, an empty answer included, is reported (CS-17).
  _ => throw FormatException('Not an approximate area', answer),
};
