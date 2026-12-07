import 'dart:async';

import 'package:flutter/services.dart' show PlatformException;
import 'package:flutter_test/flutter_test.dart';
import 'package:geolocator/geolocator.dart';
import 'package:itsnearby/core/location/location_store.dart';

/// The phone's location in a test (ST-024): answers the geolocator plugin's calls and records
/// them. Installed with [useFakeGeolocator], which puts the real one back after the test.
class FakeGeolocator extends GeolocatorPlatform {
  var isServiceEnabled = true;
  var permission = LocationPermission.denied;

  /// What the permission prompt answers.
  var answerToPrompt = LocationPermission.whileInUse;

  /// The next fix, or what it throws; a [Completer]'s future holds it back.
  FutureOr<Position> Function() fix = () => positionAt(12.935_24, 77.624_48);

  final calls = <String>[];
  LocationSettings? lastSettings;

  @override
  Future<bool> isLocationServiceEnabled() async {
    calls.add('isLocationServiceEnabled');
    return isServiceEnabled;
  }

  @override
  Future<LocationPermission> checkPermission() async {
    calls.add('checkPermission');
    return permission;
  }

  @override
  Future<LocationPermission> requestPermission() async {
    calls.add('requestPermission');
    return permission = answerToPrompt;
  }

  @override
  Future<Position> getCurrentPosition({LocationSettings? locationSettings}) async {
    calls.add('getCurrentPosition');
    lastSettings = locationSettings;
    return fix();
  }

  @override
  Future<bool> openAppSettings() async {
    calls.add('openAppSettings');
    return true;
  }

  @override
  Future<bool> openLocationSettings() async {
    calls.add('openLocationSettings');
    return true;
  }
}

FakeGeolocator useFakeGeolocator() {
  final real = GeolocatorPlatform.instance;
  final fake = FakeGeolocator();
  GeolocatorPlatform.instance = fake;
  addTearDown(() => GeolocatorPlatform.instance = real);
  return fake;
}

Position positionAt(double latitude, double longitude, {double accuracy = 20}) => Position(
  latitude: latitude,
  longitude: longitude,
  timestamp: DateTime.utc(2026, 12, 7, 10),
  accuracy: accuracy,
  altitude: 0,
  altitudeAccuracy: 0,
  heading: 0,
  headingAccuracy: 0,
  speed: 0,
  speedAccuracy: 0,
);

/// The kept location in memory. [readFailure] / [writeFailure], when set, are thrown as the
/// Keystore would; [heldRead] / [heldWrite] hold reads / writes back until they complete.
class FakeLocationStore implements LocationStore {
  FakeLocationStore({this.kept});

  String? kept;
  final writes = <String>[];
  PlatformException? readFailure;
  PlatformException? writeFailure;
  Completer<void>? heldRead;
  Completer<void>? heldWrite;

  @override
  Future<String?> read() async {
    await heldRead?.future;
    final failure = readFailure;
    if (failure != null) throw failure;
    return kept;
  }

  @override
  Future<void> write(String kept) async {
    await heldWrite?.future;
    final failure = writeFailure;
    if (failure != null) throw failure;
    writes.add(kept);
    this.kept = kept;
  }
}

PlatformException keystoreRefused() =>
    PlatformException(code: 'Exception encountered', message: 'Keystore unavailable');
