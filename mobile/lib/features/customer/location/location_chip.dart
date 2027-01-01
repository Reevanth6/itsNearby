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

/// Where searches start from, as the screens show it: the words on the button, what a tap does
/// (null until the kept location is read), and what is said under it.
typedef SearchArea = ({String text, VoidCallback? onPressed, List<Widget> notes});

/// Names where searches start from (LOC-01.9). Nothing here asks for location or reads GPS
/// (LOC-01.1, LOC-01.8): a remembered origin is shown as last used, and with nothing chosen the
/// area the IP address is in, or "Choose your area" (owner, DEC-016). For a `build` only.
SearchArea watchSearchArea(BuildContext context, WidgetRef ref) {
  final strings = AppLocalizations.of(context);
  // Until the kept location is read the button can't say which source it will name.
  if (ref.watch(locationProvider).value == null) {
    return (text: strings.locationBengaluru, onPressed: null, notes: const []);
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
    return (text: strings.locationBengaluru, onPressed: openPicker, notes: const []);
  }
  return (
    text: originText(strings, origin),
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

/// SCR-MC-02 `LocationChip` under a search box: the area button, with its notes.
class LocationChip extends ConsumerWidget {
  const LocationChip({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final area = watchSearchArea(context, ref);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [AreaButton(area), ...area.notes],
    );
  }
}

/// The area as a round button. Its words wrap, so that they are never cut short.
class AreaButton extends StatelessWidget {
  const AreaButton(this.area, {super.key}) : _isInBar = false;

  /// Beside the logo, "last used" goes under the area's name; [fitsInBar] says if there is room.
  const AreaButton.inBar(this.area, {super.key}) : _isInBar = true;

  static const _padding = EdgeInsetsDirectional.only(start: 14, end: 6);
  static const _arrowSize = 20.0;
  static const _separator = ' · ';

  /// Beside the logo, "last used" stands under the area's name.
  static String _barTextOf(SearchArea area) => area.text.replaceFirst(_separator, '\n');

  /// Whether [area]'s words, as they are drawn, fit beside Back and the logo, with [endGap] after
  /// the button. Two lines of large letters are higher than the bar, however short.
  static bool fitsInBar(BuildContext context, SearchArea area, {required double endGap}) {
    if (!hasRoomBeside(context)) return false;
    final room =
        MediaQuery.sizeOf(context).width -
        kToolbarHeight -
        BrandLogo.size.width -
        NavigationToolbar.kMiddleSpacing -
        _padding.horizontal -
        _arrowSize -
        endGap;
    final words = TextPainter(
      text: TextSpan(text: _barTextOf(area), style: Theme.of(context).textTheme.labelMedium),
      textDirection: Directionality.of(context),
      textScaler: MediaQuery.textScalerOf(context),
    )..layout();
    final fits = words.width <= room;
    words.dispose();
    return fits;
  }

  final SearchArea area;
  final bool _isInBar;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return OutlinedButton(
      onPressed: area.onPressed,
      style: OutlinedButton.styleFrom(
        shape: const StadiumBorder(),
        padding: _padding,
        textStyle: Theme.of(context).textTheme.labelMedium,
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          Flexible(
            child: Text(
              _isInBar ? _barTextOf(area) : area.text,
              // Read as "Koramangala, search location": what it shows first, then what it sets.
              semanticsLabel: '${area.text}, ${strings.locationChipHint}',
            ),
          ),
          const Icon(Icons.arrow_drop_down, size: _arrowSize),
        ],
      ),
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
