import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_client.dart';
import '../../../core/clock.dart';
import '../../../core/error_reporting.dart';
import '../../../core/location/device_location.dart';
import '../../../core/location/location.dart';
import '../../../core/location/location_api.dart';
import '../../../core/notice_text.dart';
import '../../../l10n/generated/app_localizations.dart';

/// "Use current location" (LOC-01.1): Android asks for permission only after this tap, for one
/// foreground fix (D029). With no fix, it says why, offers the settings where they can help, and
/// sends the user to the locality search (LOC-01.2 screen).
class CurrentLocationButton extends ConsumerStatefulWidget {
  const CurrentLocationButton({super.key, required this.onChoose, required this.onUnavailable});

  final ValueChanged<Choice> onChoose;

  /// No fix: the picker focuses the locality search.
  final VoidCallback onUnavailable;

  @override
  ConsumerState<CurrentLocationButton> createState() => _CurrentLocationButtonState();
}

class _CurrentLocationButtonState extends ConsumerState<CurrentLocationButton> {
  var _isLocating = false;
  FixFailure? _failure;

  Future<void> _locate() async {
    setState(() {
      _isLocating = true;
      _failure = null;
    });
    final dio = ref.read(dioProvider);
    final languageCode = Localizations.localeOf(context).languageCode;
    final Fix fix;
    try {
      fix = await currentFix();
    } on Object catch (error, stack) {
      if (error is! FixError) reportError(error, stack, 'while getting the current location');
      // A fix that fails after the picker closed is dropped: the user has moved on.
      if (!mounted) return;
      setState(() {
        _isLocating = false;
        _failure = error is FixError ? error.reason : FixFailure.failed;
      });
      widget.onUnavailable();
      return;
    }
    // Nor is a region asked for a fix nobody waits for.
    if (!mounted) return;
    final region = await _regionOf(dio, fix.point, languageCode);
    if (!mounted) return;
    widget.onChoose(
      CurrentChoice(
        point: fix.point,
        localityId: region.localityId,
        chosenAt: ref.read(clockProvider)(),
        isApproximate: fix.isApproximate,
        isInServiceRegion: region.isInServiceRegion,
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final failure = _failure;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        FilledButton.tonalIcon(
          onPressed: _isLocating ? null : _locate,
          icon: _isLocating
              ? const SizedBox.square(
                  dimension: 18,
                  child: CircularProgressIndicator(strokeWidth: 2),
                )
              : const Icon(Icons.my_location),
          label: Text(strings.locationUseCurrent),
          style: FilledButton.styleFrom(minimumSize: const Size.fromHeight(48)),
        ),
        if (_isLocating) NoticeText(strings.locationLocating, isError: false),
        if (failure != null) ...[
          NoticeText(
            failure == FixFailure.failed ? strings.locationFailed : strings.locationDenied,
          ),
          if (failure != FixFailure.failed)
            TextButton(
              onPressed: () => unawaited(openLocationSettingsFor(failure)),
              child: Text(strings.locationOpenSettings),
            ),
        ],
      ],
    );
  }

  /// LOC-01.6: whether the fix is inside Bengaluru. If that can't be told, the fix is still used,
  /// with the region unknown: no notice, and it can't be saved (LOC-02.1).
  static Future<ReverseGeocoded> _regionOf(Dio dio, GeoPoint point, String languageCode) async {
    const unknown = (localityId: null, isInServiceRegion: null);
    try {
      return await reverseGeocode(dio, point, languageCode);
    } on DioException {
      // Offline, or the API failed: the API has its own telemetry.
      return unknown;
    } on Object catch (error, stack) {
      reportError(error, stack, 'while reading the reverse geocoding answer');
      return unknown;
    }
  }
}
