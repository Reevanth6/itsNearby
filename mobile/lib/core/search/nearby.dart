import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../api_client.dart';
import '../error_reporting.dart';
import '../location/location.dart';
import 'search_page.dart';

// API-20.5 `GET /v1/discovery/home` (ENG-01, ST-119): the verified businesses near a point.

const _homePath = '/v1/discovery/home';

/// A stalled answer must not leave the home waiting for it.
const _nearbyTimeout = Duration(seconds: 10);

/// Where to look, and the app's language for the names. A record, so equal queries share one
/// request.
typedef NearbyQuery = ({GeoPoint point, String languageCode});

/// The verified businesses near a point, in the search's order (ENG-01: never by plan); null when
/// they can't be had, for the home to leave out. Without the visitor's token: the answer has no
/// phone number, whoever asks. Auto-disposed, and its request cancelled then, so another place
/// drops the one before it (CS-41).
final nearbyProvider = FutureProvider.autoDispose.family<List<ResultCard>?, NearbyQuery>((
  ref,
  query,
) async {
  final cancelToken = CancelToken();
  ref.onDispose(cancelToken.cancel);
  // 3 decimals, as every point that leaves the phone (LOC-01.4).
  final point = GeoPoint.rounded(query.point.lat, query.point.lon);
  final Object? body;
  try {
    final response = await ref
        .watch(dioProvider)
        .get<Object?>(
          _homePath,
          queryParameters: {
            'lat': '${point.lat}',
            'lon': '${point.lon}',
            'lang': query.languageCode,
          },
          options: Options(receiveTimeout: _nearbyTimeout),
          cancelToken: cancelToken,
        );
    body = response.data;
  } on DioException {
    // Offline, slow, cancelled, or the API failed: it has its own telemetry.
    return null;
  }
  if (body case {'nearby': final List<dynamic> nearby}) return cardsIn(nearby);
  // A proxy's page isn't JSON; anything else is a changed API (CS-17).
  if (body is Map<String, dynamic>) {
    reportError(
      const FormatException('Not a home answer'),
      StackTrace.current,
      'while reading the businesses nearby',
    );
  }
  return null;
});
