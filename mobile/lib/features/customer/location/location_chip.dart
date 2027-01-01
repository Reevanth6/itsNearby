import 'package:flutter/semantics.dart' show AttributedString, LocaleStringAttribute;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/browser.dart';
import '../../../core/clock.dart';
import '../../../core/faults/fault_words.dart';
import '../../../core/location/location.dart';
import '../../../core/location/location_store.dart';
import '../../../core/location/stored_location.dart';
import '../../../core/look/brand_bar.dart';
import '../../../core/notice_text.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'location_picker_screen.dart';
import 'origin_text.dart';
import 'watched_origin.dart';

// The DB-IP Lite licence (CC BY 4.0) asks for this link wherever the approximate area shows.
final _dbIpPage = Uri.parse('https://db-ip.com');

/// Where searches start from, as [AreaLine] shows it: the area (null while none is chosen), what a
/// tap on its button does (null until the kept location is read), and what is said under it.
typedef SearchArea = ({String? line, VoidCallback? onPressed, List<Widget> notes});

/// Names where searches start from (LOC-01.9). Nothing here asks for location or reads GPS
/// (LOC-01.1, LOC-01.8): a remembered origin is shown as last used, and with nothing chosen the
/// area the IP address is in, or "Choose your area" (owner, DEC-016). For a `build` only.
SearchArea watchSearchArea(BuildContext context, WidgetRef ref) {
  final strings = AppLocalizations.of(context);
  // Until the kept location is read the button can't say which source it will name.
  if (ref.watch(locationProvider).value == null) {
    return (line: strings.locationBengaluru, onPressed: null, notes: const []);
  }

  void openPicker() => Navigator.of(context).push(
    MaterialPageRoute<void>(
      settings: const RouteSettings(name: AppScreens.location),
      builder: (_) => const LocationPickerScreen(),
    ),
  );
  final origin = watchOrigin(context, ref);
  // Nor until the approximate area is known.
  if (origin == null) {
    return (line: strings.locationBengaluru, onPressed: openPicker, notes: const []);
  }
  return (
    line: areaText(strings, origin),
    onPressed: openPicker,
    notes: switch (origin) {
      // The button itself asks for an area (DEC-016).
      NoOrigin() => const [],
      ApproximateOrigin(area: ApproximateArea(:final attribution?)) => [
        TextButton(
          onPressed: () => openInBrowser(context, _dbIpPage),
          child: _EnglishText(attribution),
        ),
      ],
      ApproximateOrigin() => const [],
      ChosenOrigin(:final choice, :final isStale) => [
        // LOC-01.6: searching outside Bengaluru is still allowed.
        if (choice is CurrentChoice && choice.isInServiceRegion == false) ...[
          NoticeText(strings.locationOutside(strings.appName), isError: false),
          if (choice.nearestServedArea case final nearest?)
            ..._nearestServed(ref, strings, nearest),
        ],
        // LOC-01.8: a remembered fix is never refreshed on its own.
        if (isStale) TextButton(onPressed: openPicker, child: Text(strings.locationStale)),
      ],
    },
  );
}

/// The nearest area that is served, and one tap to search from it as if it were picked by its name
/// (LOC-01.6, ST-119).
List<Widget> _nearestServed(WidgetRef ref, AppLocalizations strings, ServedArea nearest) {
  final locality = nearest.locality;
  return [
    NoticeText(strings.locationNearestServed(locality.name, nearest.distanceKm), isError: false),
    TextButton(
      onPressed: () => ref
          .read(locationProvider.notifier)
          .choose(LocalityChoice.from(locality, chosenAt: ref.read(clockProvider)())),
      child: Text(strings.locationSearchNear(locality.name)),
    ),
  ];
}

/// SCR-MC-02 `LocationChip` under a search box: the area and the way to change it, with its notes.
class LocationChip extends ConsumerWidget {
  const LocationChip({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final area = watchSearchArea(context, ref);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [AreaLine(area), ...area.notes],
    );
  }
}

/// "Near Jayanagar" with "Change area" at the end of the line, or under it for large letters
/// (ST-097). With no area yet it is one button that asks for it (DEC-016).
class AreaLine extends StatelessWidget {
  const AreaLine(this.area, {super.key});

  final SearchArea area;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final line = area.line;
    final link = Theme.of(context).textTheme.labelMedium;
    final button = TextButton(
      onPressed: area.onPressed,
      style: TextButton.styleFrom(
        padding: const EdgeInsets.symmetric(horizontal: 4),
        textStyle: link?.copyWith(decoration: TextDecoration.underline),
      ),
      child: Text(line == null ? strings.locationNone : strings.locationChange),
    );
    final words = Row(
      spacing: 8,
      children: [
        const Icon(Icons.place_outlined, size: 20),
        if (line == null) Flexible(child: button) else Expanded(child: Text(line, style: link)),
      ],
    );
    if (line == null) return words;
    if (hasRoomBeside(context)) {
      return Row(
        spacing: 8,
        children: [
          Expanded(child: words),
          button,
        ],
      );
    }
    return Column(crossAxisAlignment: CrossAxisAlignment.start, children: [words, button]);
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
