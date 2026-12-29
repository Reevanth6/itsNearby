import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/api_client.dart';
import '../../core/look/brand_bar.dart';
import '../../core/search/nearby.dart';
import '../../l10n/generated/app_localizations.dart';
import '../account/account_button.dart';
import '../account/legal_button.dart';
import 'all_categories_screen.dart';
import 'category_list_screen.dart';
import 'location/location_chip.dart';
import 'nearby_section.dart';
import 'search/recent_searches_section.dart';
import 'search/search_box_button.dart';

/// SCR-MC-03 unified home (D009): search first, with the recent searches under the location chip
/// (ENG-02), the verified businesses nearby (ENG-01), then the cluster shortcuts with "All
/// categories" last (DEC-011).
class CustomerHomeScreen extends ConsumerWidget {
  const CustomerHomeScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    // Admin-chosen, in their order, only clusters that have categories (08 G-4).
    final request = (languageCode: Localizations.localeOf(context).languageCode, shortcuts: true);

    return Scaffold(
      // The mode switch is in the account menu (SCR-MC-15, AC-m1.1, AC-m1.2).
      appBar: const BrandBar(actions: [LegalButton(), AccountButton()]),
      body: RefreshIndicator(
        onRefresh: () {
          ref.invalidate(nearbyProvider);
          return ref.refresh(clustersProvider(request).future);
        },
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            const SearchBoxButton(),
            const SizedBox(height: 8),
            // SCR-MC-03: the location chip with the search bar (ST-024).
            const LocationChip(),
            const RecentSearchesSection(),
            const NearbySection(),
            const SizedBox(height: 16),
            Text(strings.browseCategories, style: Theme.of(context).textTheme.titleMedium),
            const SizedBox(height: 8),
            _Shortcuts(request: request),
          ],
        ),
      ),
    );
  }
}

/// The cluster shortcuts with "All categories" last. "All categories" stays reachable while the
/// shortcuts can't load.
class _Shortcuts extends ConsumerWidget {
  const _Shortcuts({required this.request});

  final ClusterQuery request;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final allCategories = (
      label: strings.allCategories,
      onPressed: () => Navigator.restorablePush(context, AllCategoriesScreen.route),
    );

    return ref
        .watch(clustersProvider(request))
        .when(
          data: (clusters) => _ShortcutGrid(
            tiles: [
              for (final cluster in clusters)
                (label: cluster.name, onPressed: () => openCluster(context, cluster)),
              allCategories,
            ],
          ),
          loading: () => const Center(child: CircularProgressIndicator()),
          error: (_, _) => Column(
            children: [
              // A button, not only pull-to-refresh: one tap is enough to retry (WCAG 2.1 AA 2.5.1).
              Row(
                children: [
                  Expanded(child: Text(strings.categoriesUnavailable)),
                  TextButton(
                    onPressed: () => ref.invalidate(clustersProvider(request)),
                    child: Text(strings.tryAgain),
                  ),
                ],
              ),
              _ShortcutGrid(tiles: [allCategories]),
            ],
          ),
        );
  }
}

typedef _Shortcut = ({String label, VoidCallback onPressed});

/// Two buttons a row, or one for large letters, each named by its cluster and growing with its
/// text, so long names wrap instead of clipping (NFR-11.1: 48 dp targets).
class _ShortcutGrid extends StatelessWidget {
  const _ShortcutGrid({required this.tiles});

  static const _gap = 8.0;

  final List<_Shortcut> tiles;

  @override
  Widget build(BuildContext context) {
    return LayoutBuilder(
      builder: (context, constraints) {
        final width = hasRoomBeside(context)
            ? (constraints.maxWidth - _gap) / 2
            : constraints.maxWidth;
        return Wrap(
          spacing: _gap,
          runSpacing: _gap,
          children: [
            for (final tile in tiles)
              SizedBox(
                width: width,
                child: OutlinedButton(
                  style: OutlinedButton.styleFrom(minimumSize: const Size.fromHeight(56)),
                  onPressed: tile.onPressed,
                  child: Text(tile.label, textAlign: TextAlign.center),
                ),
              ),
          ],
        );
      },
    );
  }
}
