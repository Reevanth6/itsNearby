import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/clock.dart';
import '../../../core/location/location.dart';
import '../../../core/location/location_api.dart';
import '../../../core/location/location_store.dart';
import '../../../core/location/stored_location.dart';

/// Where searches start from now (LOC-01.9), or null until it is known: the kept location is being
/// read, or with nothing chosen (LOC-01.7) the approximate area is being asked for, which never
/// fails (a failed lookup is no area). For a `build` only.
Origin? watchOrigin(BuildContext context, WidgetRef ref) {
  final stored = ref.watch(locationProvider).value;
  if (stored == null) return null;
  final approximate = needsApproximateArea(stored)
      ? ref.watch(approximateAreaProvider(Localizations.localeOf(context).languageCode))
      : const AsyncData<ApproximateArea?>(null);
  return approximate is AsyncData<ApproximateArea?>
      ? activeOrigin(stored, approximate.value, ref.watch(clockProvider)())
      : null;
}
