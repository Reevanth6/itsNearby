import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/isolated.dart';
import '../../core/location/location.dart';
import '../../core/location/stored_location.dart';
import '../../core/search/nearby.dart';
import '../../core/search/search_page.dart';
import '../../l10n/generated/app_localizations.dart';
import 'location/watched_origin.dart';
import 'profile/branch_profile_screen.dart';
import 'results/result_text.dart';
import 'verified_mark.dart';

/// "Nearby" on the home (ENG-01, SCR-MC-03, DEC-104): verified businesses around where searches
/// start from, in a row that scrolls sideways, ordered as the search orders them and never by plan.
/// Nothing shows before a place is known, or when the answer fails.
class NearbySection extends ConsumerWidget {
  const NearbySection({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final area = _areaOf(watchOrigin(context, ref));
    if (area == null) return const SizedBox.shrink();
    final strings = AppLocalizations.of(context);
    final query = (point: area.point, languageCode: Localizations.localeOf(context).languageCode);
    final nearby = ref.watch(nearbyProvider(query));
    final Widget body;
    switch (nearby) {
      case AsyncData(value: null) || AsyncError():
        return const SizedBox.shrink();
      case AsyncData(value: final cards?) when cards.isEmpty:
        body = Text(_emptyText(strings, area.name));
      case AsyncData(value: final cards?):
        body = _CardRow(cards);
      case AsyncLoading():
        body = const _Skeleton();
    }
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        const SizedBox(height: 16),
        Semantics(
          header: true,
          child: Text(strings.nearbyTitle, style: Theme.of(context).textTheme.titleMedium),
        ),
        const SizedBox(height: 8),
        body,
      ],
    );
  }

  static String _emptyText(AppLocalizations strings, String? areaName) =>
      areaName == null ? strings.nearbyEmptyNearYou : strings.nearbyEmptyNear(areaName);
}

/// Where to look, and the area's name when it is one: a fix or a saved place has none, as "near
/// Home" or "near Current location" would read wrong. Null while no place is known.
({GeoPoint point, String? name})? _areaOf(Origin? origin) => switch (origin) {
  ChosenOrigin(choice: LocalityChoice(:final point, :final label)) => (point: point, name: label),
  ChosenOrigin(:final choice) => (point: choice.point, name: null),
  ApproximateOrigin(:final area) => (point: area.locality.centroid, name: area.locality.name),
  NoOrigin() || null => null,
};

/// The cards beside each other, as high as the highest, whatever the size of the letters.
class _CardRow extends StatelessWidget {
  const _CardRow(this.cards);

  static const _gap = 12.0;

  final List<ResultCard> cards;

  @override
  Widget build(BuildContext context) => SingleChildScrollView(
    scrollDirection: Axis.horizontal,
    child: IntrinsicHeight(
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        spacing: _gap,
        children: [for (final card in cards) _NearbyCard(card)],
      ),
    ),
  );
}

/// One business, read as one button: its name, where it is, and that it is verified. A tap opens
/// its page (SCR-MC-07), where Call and Directions are.
class _NearbyCard extends StatelessWidget {
  const _NearbyCard(this.card);

  static const _width = 248.0;

  final ResultCard card;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final place = placeText(strings, card);
    final where = [?card.localityName, ?place?.shown].join(' · ');
    final trust = trustLabels(strings, card);
    void open() => BranchProfileScreen.open(context, card.branchId);
    return Semantics(
      container: true,
      button: true,
      // "~2.4 km" is said "About 2.4 km" (ST-051 UX §19).
      label: [card.title, ?card.localityName, ?place?.spoken, ...trust].join(', '),
      onTap: open,
      customSemanticsActions: card.isVerifiedProvider ? verifiedMeaningAction(context) : null,
      child: ExcludeSemantics(
        child: SizedBox(
          width: _width,
          child: Card(
            margin: EdgeInsets.zero,
            clipBehavior: Clip.antiAlias,
            child: InkWell(
              onTap: open,
              child: VerifiedMarkReach(
                child: Padding(
                  padding: const EdgeInsets.all(14),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    spacing: 6,
                    children: [
                      Text(isolated(card.title), style: Theme.of(context).textTheme.titleSmall),
                      if (where.isNotEmpty)
                        Text(where, style: Theme.of(context).textTheme.bodySmall),
                      if (card.isVerifiedProvider) const VerifiedMark(),
                    ],
                  ),
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}

/// The row's place while it loads, said once.
class _Skeleton extends StatelessWidget {
  const _Skeleton();

  static const _height = 96.0;

  @override
  Widget build(BuildContext context) => Semantics(
    container: true,
    label: AppLocalizations.of(context).nearbyLoading,
    liveRegion: true,
    child: Container(
      height: _height,
      decoration: BoxDecoration(
        color: Theme.of(context).colorScheme.surfaceContainerHighest,
        borderRadius: BorderRadius.circular(12),
      ),
    ),
  );
}
