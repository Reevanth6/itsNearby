import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:geolocator/geolocator.dart';
import 'package:itsnearby/core/location/device_location.dart';
import 'package:itsnearby/core/location/location.dart';

import '../../support/location.dart';

// "Use current location" on the phone (LOC-01.1, LOC-01.2, D029): one foreground fix.

Matcher _failsWith(FixFailure reason) =>
    throwsA(isA<FixError>().having((error) => error.reason, 'reason', reason));

void main() {
  test(
    'asks for permission only now, then takes one balanced fix rounded to 3 dp (LOC-01.4)',
    () async {
      final geolocator = useFakeGeolocator();

      final fix = await currentFix();

      expect(fix.point, const GeoPoint(12.935, 77.624));
      expect(fix.isApproximate, isFalse);
      expect(geolocator.calls, [
        'isLocationServiceEnabled',
        'checkPermission',
        'requestPermission',
        'getCurrentPosition',
      ]);
      final settings = geolocator.lastSettings! as AndroidSettings;
      expect(settings.accuracy, LocationAccuracy.medium);
      expect(settings.timeLimit, fixTimeLimit);
      // D029: Android 7–8.1 let an app start a foreground service without a permission, so the
      // fix must never ask for a foreground notification.
      expect(settings.foregroundNotificationConfig, isNull);
    },
  );

  test('does not ask again once location is allowed', () async {
    final geolocator = useFakeGeolocator()..permission = LocationPermission.whileInUse;

    await currentFix();

    expect(geolocator.calls, isNot(contains('requestPermission')));
  });

  for (final (accuracy, isApproximate) in [(1000.0, false), (1000.5, true), (2000.0, true)]) {
    test('calls a fix accurate to $accuracy m approximate: $isApproximate (SCR-MC-02)', () async {
      useFakeGeolocator()
        ..permission = LocationPermission.whileInUse
        ..fix = () => positionAt(12.97, 77.59, accuracy: accuracy);

      expect((await currentFix()).isApproximate, isApproximate);
    });
  }

  test('says location is off for the phone, without asking for permission', () async {
    final geolocator = useFakeGeolocator()..isServiceEnabled = false;

    await expectLater(currentFix(), _failsWith(FixFailure.serviceOff));
    expect(geolocator.calls, ['isLocationServiceEnabled']);
  });

  for (final answer in [LocationPermission.denied, LocationPermission.deniedForever]) {
    test('says location was refused when the prompt answers ${answer.name}', () async {
      final geolocator = useFakeGeolocator()..answerToPrompt = answer;

      await expectLater(currentFix(), _failsWith(FixFailure.denied));
      expect(geolocator.calls, isNot(contains('getCurrentPosition')));
    });
  }

  test('does not prompt again after a refusal for good: Android would not show it', () async {
    final geolocator = useFakeGeolocator()..permission = LocationPermission.deniedForever;

    await expectLater(currentFix(), _failsWith(FixFailure.denied));
    expect(geolocator.calls, ['isLocationServiceEnabled', 'checkPermission']);
  });

  for (final (what, thrown, reason) in <(String, Object, FixFailure)>[
    ('no fix within 10 s', TimeoutException('fix'), FixFailure.failed),
    ('a refusal while it waited', const PermissionDeniedException('denied'), FixFailure.denied),
    (
      'location turned off while it waited',
      const LocationServiceDisabledException(),
      FixFailure.serviceOff,
    ),
  ]) {
    test('says why for $what', () async {
      useFakeGeolocator()
        ..permission = LocationPermission.whileInUse
        ..fix = () => throw thrown;

      await expectLater(currentFix(), _failsWith(reason));
    });
  }

  test('lets anything else through, for the caller to report', () async {
    useFakeGeolocator()
      ..permission = LocationPermission.whileInUse
      ..fix = () => throw StateError('plugin');

    await expectLater(currentFix(), throwsStateError);
  });

  test('names its failure', () {
    expect('${const FixError(FixFailure.serviceOff)}', 'FixError(serviceOff)');
  });

  test('opens the phone\'s location settings when location is off, else the app\'s', () async {
    final geolocator = useFakeGeolocator();

    expect(await openLocationSettingsFor(FixFailure.serviceOff), isTrue);
    expect(await openLocationSettingsFor(FixFailure.denied), isTrue);

    expect(geolocator.calls, ['openLocationSettings', 'openAppSettings']);
  });
}
