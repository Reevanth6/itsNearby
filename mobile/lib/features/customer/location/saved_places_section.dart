import 'dart:math';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/clock.dart';
import '../../../core/location/location.dart';
import '../../../core/location/location_store.dart';
import '../../../core/notice_text.dart';
import '../../../core/random_id.dart';
import '../../../core/utf16_length_limiting_formatter.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'origin_text.dart';

/// LOC-02 for guests: places kept on this phone, chosen without changing the others (AC-LOC-02).
/// Synced places and the offer to merge these at sign-in are ST-072 (ARC-07.2).
class SavedPlacesSection extends ConsumerWidget {
  const SavedPlacesSection({
    super.key,
    required this.places,
    required this.savable,
    required this.onChoose,
  });

  final List<SavedPlace> places;

  /// The current origin, when it can be saved ([savableChoice]).
  final Choice? savable;
  final ValueChanged<Choice> onChoose;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final savable = this.savable;
    if (places.isEmpty && savable == null) return const SizedBox.shrink();

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        const SizedBox(height: 24),
        Semantics(
          header: true,
          child: Text(strings.locationSaved, style: Theme.of(context).textTheme.titleMedium),
        ),
        for (final place in places)
          ListTile(
            title: Text(placeName(strings, place.name)),
            subtitle: place.localityName == null ? null : Text(place.localityName!),
            onTap: () => onChoose(SavedChoice.from(place, chosenAt: ref.read(clockProvider)())),
            trailing: IconButton(
              icon: const Icon(Icons.delete_outline),
              tooltip: strings.locationRemove(placeName(strings, place.name)),
              onPressed: () => ref.read(locationProvider.notifier).removePlace(place.id),
            ),
          ),
        if (savable != null) _SavePlaceForm(savable: savable),
      ],
    );
  }
}

class _SavePlaceForm extends ConsumerStatefulWidget {
  const _SavePlaceForm({required this.savable});

  final Choice savable;

  @override
  ConsumerState<_SavePlaceForm> createState() => _SavePlaceFormState();
}

class _SavePlaceFormState extends ConsumerState<_SavePlaceForm> {
  final _name = TextEditingController();
  var _label = SavedLocationLabel.home;
  ({String text, bool isError})? _message;

  @override
  void dispose() {
    _name.dispose();
    super.dispose();
  }

  void _save() {
    final strings = AppLocalizations.of(context);
    final name = switch (_label) {
      SavedLocationLabel.home => const PlaceName.home(),
      SavedLocationLabel.work => const PlaceName.work(),
      SavedLocationLabel.other => PlaceName.other(_name.text.trim()),
    };
    final savable = widget.savable;
    final problem = ref
        .read(locationProvider.notifier)
        .savePlace(
          SavedPlace(
            id: randomId(Random.secure()),
            name: name,
            point: savable.point,
            localityId: savable.localityId,
            localityName: savable is LocalityChoice ? savable.label : null,
          ),
        );
    if (problem != null) {
      setState(() => _message = (text: _problemText(strings, problem), isError: true));
      return;
    }
    _name.clear();
    setState(
      () => _message = (text: strings.locationSavedPlace(placeName(strings, name)), isError: false),
    );
  }

  String _problemText(AppLocalizations strings, SavePlaceProblem problem) => switch (problem) {
    SavePlaceProblem.nameRequired => strings.locationNameRequired,
    SavePlaceProblem.nameTaken => strings.locationNameTaken(_name.text.trim()),
    SavePlaceProblem.tooMany => strings.locationTooMany(maxSavedPlaces),
  };

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final message = _message;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        const SizedBox(height: 16),
        Text(strings.locationSaveAs(choiceName(strings, widget.savable))),
        const SizedBox(height: 8),
        SegmentedButton<SavedLocationLabel>(
          segments: [
            ButtonSegment(value: SavedLocationLabel.home, label: Text(strings.locationHome)),
            ButtonSegment(value: SavedLocationLabel.work, label: Text(strings.locationWork)),
            ButtonSegment(value: SavedLocationLabel.other, label: Text(strings.locationOther)),
          ],
          selected: {_label},
          onSelectionChanged: (selected) => setState(() => _label = selected.single),
        ),
        if (_label == SavedLocationLabel.other) ...[
          const SizedBox(height: 8),
          TextField(
            controller: _name,
            // UTF-16 code units, as the name is checked when it is read back (a Kannada letter
            // can be several).
            inputFormatters: const [Utf16LengthLimitingTextInputFormatter(maxPlaceNameLength)],
            decoration: InputDecoration(
              labelText: strings.locationPlaceName,
              border: const OutlineInputBorder(),
            ),
          ),
        ],
        const SizedBox(height: 8),
        FilledButton(onPressed: _save, child: Text(strings.locationSave)),
        if (message != null) NoticeText(message.text, isError: message.isError),
      ],
    );
  }
}
