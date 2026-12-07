import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../api_client.dart';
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
/// both null when the lookup failed and the region is unknown.
typedef ReverseGeocoded = ({String? localityId, bool? isInServiceRegion});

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
  // An empty or unexpected answer throws; the caller treats it as a failed lookup.
  final answer = response.data!;
  return (
    localityId: answer['localityId'] as String?,
    isInServiceRegion: answer['isInServiceRegion'] as bool,
  );
}
