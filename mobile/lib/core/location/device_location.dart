import 'dart:async';

import 'package:geolocator/geolocator.dart';

import 'location.dart';

/// SCR-MC-02: a fix that takes longer shows "Couldn't get location".
const fixTimeLimit = Duration(seconds: 10);

enum FixFailure {
  /// The user refused location to the app, now or for good (LOC-01.2 screen).
  denied,

  /// Location is off for the whole phone.
  serviceOff,

  /// No fix in time, or the phone couldn't get one.
  failed,
}

class FixError implements Exception {
  const FixError(this.reason);

  final FixFailure reason;

  @override
  String toString() => 'FixError(${reason.name})';
}

typedef Fix = ({GeoPoint point, bool isApproximate});

/// One foreground fix (LOC-01.1, D029), asked for only when the user taps "Use current location":
/// the permission prompt, if Android still shows it, comes now and never at start. No updates
/// follow and nothing runs in the background (LOC-01.2). Throws [FixError].
Future<Fix> currentFix() async {
  if (!await Geolocator.isLocationServiceEnabled()) throw const FixError(FixFailure.serviceOff);
  var permission = await Geolocator.checkPermission();
  if (permission == LocationPermission.denied) permission = await Geolocator.requestPermission();
  if (permission == LocationPermission.denied || permission == LocationPermission.deniedForever) {
    throw const FixError(FixFailure.denied);
  }
  try {
    final position = await Geolocator.getCurrentPosition(
      // Balanced power: about 100 m, plenty for a search origin and quicker than GPS indoors.
      locationSettings: AndroidSettings(accuracy: LocationAccuracy.medium, timeLimit: fixTimeLimit),
    );
    return (
      point: GeoPoint.rounded(position.latitude, position.longitude),
      // "Approximate" location only (Android 12+) gives about 2 km: LOC-01.4's label.
      isApproximate: position.accuracy > approximateFixMetres,
    );
  } on TimeoutException {
    throw const FixError(FixFailure.failed);
  } on PermissionDeniedException {
    throw const FixError(FixFailure.denied);
  } on LocationServiceDisabledException {
    throw const FixError(FixFailure.serviceOff);
  }
}

/// SCR-MC-02 "Open settings": the app's settings after a refusal, the phone's location settings
/// when location is off.
Future<bool> openLocationSettingsFor(FixFailure reason) => reason == FixFailure.serviceOff
    ? Geolocator.openLocationSettings()
    : Geolocator.openAppSettings();
