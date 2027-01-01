import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/clock.dart';
import '../../../core/faults/fault_words.dart';
import '../../../core/location/location.dart';
import '../../../core/location/location_api.dart';
import '../../../core/location/location_store.dart';
import '../../../core/location/stored_location.dart';
import '../../../core/search/results_query.dart';
import '../../../core/search/results_query_json.dart';
import '../location/location_picker_screen.dart';
import 'results_screen.dart';

/// Opens the results for [text] or a [category] (SCR-MC-05's entries; ST-036 design §2). With no
/// origin at all (DEC-016) a category's results ask for an area first, and leaving the picker
/// without one stays here; a typed search is sent as it is, as its text may name a place
/// (SRCH-03.1), and the results ask for an area if the API needs one. [queryPlace] is the choice
/// made about that place, if any.
Future<void> openResults(
  BuildContext context,
  WidgetRef ref, {
  String text = '',
  SearchCategory? category,
  String? queryPlace,
}) async {
  final navigator = Navigator.of(context);
  final languageCode = Localizations.localeOf(context).languageCode;
  var origin = await searchOrigin(ref, languageCode);
  if (origin == null && text.isEmpty) {
    await navigator.push(
      MaterialPageRoute<void>(
        settings: const RouteSettings(name: AppScreens.location),
        builder: (_) => const LocationPickerScreen(),
      ),
    );
    origin = await searchOrigin(ref, languageCode);
    if (origin == null) return;
  }
  // Restorable: Android brings the results back after ending the app (SRCH-06.1, design §13).
  navigator.restorablePush(
    ResultsScreen.route,
    arguments: resultsQueryToJson(
      ResultsQuery(text: text, category: category, queryPlace: queryPlace, origin: origin),
    ),
  );
}

/// The point a search starts from now (LOC-01.9), or null when nothing is known (DEC-016). The
/// approximate area is waited for only while nothing is chosen, as the chip asks for it then.
Future<GeoPoint?> searchOrigin(WidgetRef ref, String languageCode) async {
  final stored = await ref.read(locationProvider.future);
  ApproximateArea? approximate;
  if (needsApproximateArea(stored)) {
    final area = approximateAreaProvider(languageCode);
    // Kept while it is read: an auto-disposed lookup nothing else watches would be dropped.
    final subscription = ref.listenManual(area, (_, _) {});
    try {
      approximate = await ref.read(area.future);
    } finally {
      subscription.close();
    }
  }
  return originPoint(activeOrigin(stored, approximate, ref.read(clockProvider)()));
}
