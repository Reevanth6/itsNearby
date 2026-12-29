import 'package:dio/dio.dart';

import '../error_reporting.dart';
import 'device_location.dart';
import 'location.dart';
import 'location_api.dart';

/// "Use current location" (LOC-01.1): one foreground fix, then whether it is inside Bengaluru
/// (LOC-01.6), as the origin chosen at [clock]'s time. Throws [FixError], or what the location
/// plugin throws, when there is no fix. A region that can't be told leaves the fix usable with the
/// region unknown: no notice, and it can't be saved (LOC-02.1). Cancelling [cancelToken] (the
/// picker closed) stops the region lookup; the caller drops the answer.
Future<CurrentChoice> currentLocationChoice(
  Dio dio, {
  required String languageCode,
  required DateTime Function() clock,
  required CancelToken cancelToken,
}) async {
  final fix = await currentFix();
  final region = await _regionOf(dio, fix.point, languageCode, cancelToken);
  return CurrentChoice(
    point: fix.point,
    localityId: region.localityId,
    chosenAt: clock(),
    isApproximate: fix.isApproximate,
    isInServiceRegion: region.isInServiceRegion,
    nearestServedArea: region.nearestServedArea,
  );
}

Future<ReverseGeocoded> _regionOf(
  Dio dio,
  GeoPoint point,
  String languageCode,
  CancelToken cancelToken,
) async {
  const unknown = (localityId: null, isInServiceRegion: null, nearestServedArea: null);
  try {
    return await reverseGeocode(dio, point, languageCode, cancelToken: cancelToken);
  } on DioException {
    // Offline, cancelled, or the API failed: the API has its own telemetry.
    return unknown;
  } on Object catch (error, stack) {
    reportError(error, stack, 'while reading the reverse geocoding answer');
    return unknown;
  }
}
