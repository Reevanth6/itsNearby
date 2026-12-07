import 'package:flutter/semantics.dart' show AttributedString, LocaleStringAttribute;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/browser.dart';
import '../../../core/clock.dart';
import '../../../core/location/location.dart';
import '../../../core/location/location_api.dart';
import '../../../core/location/location_store.dart';
import '../../../core/location/stored_location.dart';
import '../../../core/notice_text.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'location_picker_screen.dart';
import 'origin_text.dart';

// The DB-IP Lite licence (CC BY 4.0) asks for this link wherever the approximate area shows.
final _dbIpPage = Uri.parse('https://db-ip.com');

/// SCR-MC-02 `LocationChip` under the home's search box: names where searches start from
/// (LOC-01.9) and opens the picker. Nothing here asks for location or reads GPS (LOC-01.1,
/// LOC-01.8): a remembered origin is shown as last used, and with nothing chosen the area the IP
/// address is in, or "Choose your area" (owner, DEC-016).
class LocationChip extends ConsumerWidget {
  const LocationChip({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final stored = ref.watch(locationProvider).value;
    // Until the kept location is read the chip can't say which source it will name.
    if (stored == null) return _ChipButton(text: strings.locationBengaluru, onPressed: null);

    void openPicker() =>
        Navigator.of(context)
            .push(MaterialPageRoute<void>(builder: (_) => const LocationPickerScreen()));
    // LOC-01.7: asked only while nothing is chosen or remembered. It never fails (a failed lookup
    // is null), so until it answers the chip can't say which source it will name.
    final approximate = needsApproximateArea(stored)
        ? ref.watch(approximateAreaProvider(Localizations.localeOf(context).languageCode))
        : const AsyncData<ApproximateArea?>(null);
    if (approximate is! AsyncData<ApproximateArea?>) {
      return _ChipButton(text: strings.locationBengaluru, onPressed: openPicker);
    }

    final origin = activeOrigin(stored, approximate.value, ref.watch(clockProvider)());
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        _ChipButton(text: originText(strings, origin), onPressed: openPicker),
        ...switch (origin) {
          // The chip itself asks for an area (DEC-016).
          NoOrigin() => const <Widget>[],
          ApproximateOrigin(area: ApproximateArea(:final attribution?)) => [
            TextButton(
              onPressed: () => openInBrowser(context, _dbIpPage),
              child: _EnglishText(attribution),
            ),
          ],
          ApproximateOrigin() => const <Widget>[],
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

/// The licence's own wording, in English in both languages: marked as English, so a Kannada screen
/// reader reads it with an English voice (NFR-11, WCAG 2.1 AA 3.1.2).
class _EnglishText extends StatelessWidget {
  const _EnglishText(this.text);

  final String text;

  @override
  Widget build(BuildContext context) => Semantics(
    attributedLabel: AttributedString(
      text,
      attributes: [
        LocaleStringAttribute(
          range: TextRange(start: 0, end: text.length),
          locale: const Locale('en'),
        ),
      ],
    ),
    excludeSemantics: true,
    child: Text(text),
  );
}
