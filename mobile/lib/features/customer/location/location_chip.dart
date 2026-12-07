import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/clock.dart';
import '../../../core/location/location.dart';
import '../../../core/location/stored_location.dart';
import '../../../core/location/location_store.dart';
import '../../../core/notice_text.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'location_picker_screen.dart';
import 'origin_text.dart';

/// SCR-MC-02 `LocationChip` under the home's search box: names where searches start from
/// (LOC-01.9) and opens the picker. Nothing here asks for location or reads GPS (LOC-01.1,
/// LOC-01.8): a remembered origin is shown as last used.
class LocationChip extends ConsumerWidget {
  const LocationChip({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final stored = ref.watch(locationProvider).value;
    // Until the kept location is read the chip can't say which source it will name.
    if (stored == null) return _ChipButton(text: strings.locationBengaluru, onPressed: null);

    final origin = activeOrigin(stored, ref.watch(clockProvider)());
    void openPicker() =>
        Navigator.of(context)
            .push(MaterialPageRoute<void>(builder: (_) => const LocationPickerScreen()));

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        _ChipButton(text: originText(strings, origin), onPressed: openPicker),
        ...switch (origin) {
          // LOC-01.3: nothing chosen yet.
          DefaultOrigin() => [
            Text(strings.locationDefaultBanner),
            TextButton(onPressed: openPicker, child: Text(strings.locationSetArea)),
          ],
          ChosenOrigin(:final choice, :final isStale) => [
            // LOC-01.6: searching outside Bengaluru is still allowed.
            if (choice is CurrentChoice && choice.isInServiceRegion == false)
              NoticeText(strings.locationOutside, isError: false),
            // LOC-01.8: a remembered fix is never refreshed on its own.
            if (isStale) TextButton(onPressed: openPicker, child: Text(strings.locationStale)),
          ],
        },
      ],
    );
  }
}

class _ChipButton extends StatelessWidget {
  const _ChipButton({required this.text, required this.onPressed});

  final String text;
  final VoidCallback? onPressed;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return TextButton.icon(
      onPressed: onPressed,
      icon: const Icon(Icons.place_outlined),
      // Read as "Koramangala, search location": what it shows first, then what it sets.
      label: Text(text, semanticsLabel: '$text, ${strings.locationChipHint}'),
      style: TextButton.styleFrom(minimumSize: const Size(48, 48)),
    );
  }
}
