import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/clock.dart';
import '../../../core/location/location.dart';
import '../../../core/location/location_store.dart';
import '../../../core/location/stored_location.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'current_location_button.dart';
import 'locality_search.dart';
import 'saved_places_section.dart';

/// SCR-MC-02 location picker, with no map (ADR-13): current location, locality search and saved
/// places; no Bengaluru centre (owner, DEC-016). Choosing closes it; the chip then names the
/// choice.
class LocationPickerScreen extends ConsumerStatefulWidget {
  const LocationPickerScreen({super.key});

  @override
  ConsumerState<LocationPickerScreen> createState() => _LocationPickerScreenState();
}

class _LocationPickerScreenState extends ConsumerState<LocationPickerScreen> {
  final _searchFocus = FocusNode();

  @override
  void dispose() {
    _searchFocus.dispose();
    super.dispose();
  }

  void _choose(Choice choice) {
    ref.read(locationProvider.notifier).choose(choice);
    Navigator.of(context).pop();
  }

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    // The chip opens this only once the kept location is read.
    final stored = ref.watch(locationProvider).requireValue;
    final now = ref.watch(clockProvider);

    return Scaffold(
      appBar: AppBar(title: Text(strings.locationPicker)),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          CurrentLocationButton(onChoose: _choose, onUnavailable: _searchFocus.requestFocus),
          const SizedBox(height: 16),
          LocalitySearch(
            focusNode: _searchFocus,
            onChoose: (locality) => _choose(LocalityChoice.from(locality, chosenAt: now())),
          ),
          SavedPlacesSection(
            places: stored.savedPlaces,
            // Only a chosen origin can be saved, so the approximate area doesn't matter here.
            savable: savableChoice(activeOrigin(stored, null, now())),
            onChoose: _choose,
          ),
        ],
      ),
    );
  }
}
