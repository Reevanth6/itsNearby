import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/api_client.dart';
import '../../core/look/brand_bar.dart';
import '../../core/look/brand_colors.dart';
import '../../l10n/generated/app_localizations.dart';
import 'all_categories_screen.dart';
import 'category_list_screen.dart';

/// Admin-chosen, in their order, only clusters that have categories (08 G-4).
ClusterQuery shortcutsIn(BuildContext context) =>
    (languageCode: Localizations.localeOf(context).languageCode, shortcuts: true);

/// "Browse categories": the cluster shortcuts with "All categories" last (DEC-011), on the home and
/// on the search screen before anything is typed. "All categories" stays reachable while the
/// shortcuts can't load.
class CategoryShortcuts extends ConsumerWidget {
  const CategoryShortcuts({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        const SizedBox(height: 16),
        Semantics(
          header: true,
          child: Text(strings.browseCategories, style: Theme.of(context).textTheme.titleMedium),
        ),
        const SizedBox(height: 8),
        _tiles(context, ref, strings),
      ],
    );
  }

  static Widget _tiles(BuildContext context, WidgetRef ref, AppLocalizations strings) {
    final request = shortcutsIn(context);
    final allCategories = (
      icon: Icons.grid_view,
      label: strings.allCategories,
      onPressed: () => Navigator.restorablePush(context, AllCategoriesScreen.route),
    );
    return ref
        .watch(clustersProvider(request))
        .when(
          data: (clusters) => _ShortcutGrid(
            tiles: [
              for (final cluster in clusters)
                (
                  icon: clusterIcon(cluster.code),
                  label: cluster.name,
                  onPressed: () => openCluster(context, cluster),
                ),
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

/// The eight clusters the home shows (DEC-011), each with its picture as on the web; another
/// cluster gets the shop.
IconData clusterIcon(String code) => switch (code) {
  'HOME_SERVICES' => Icons.handyman_outlined,
  'APPLIANCE_REPAIR' => Icons.electrical_services,
  'ELECTRICAL_HARDWARE' => Icons.lightbulb_outline,
  'EVERYDAY_RETAIL' => Icons.shopping_basket_outlined,
  'CLASSES_LEARNING' => Icons.menu_book_outlined,
  'CLOTHING_TEXTILES' => Icons.checkroom_outlined,
  'AUTOMOTIVE' => Icons.two_wheeler_outlined,
  'BEAUTY_WELLNESS' => Icons.auto_awesome_outlined,
  _ => Icons.storefront_outlined,
};

typedef _Shortcut = ({IconData icon, String label, VoidCallback onPressed});

/// Two tiles a row, as high as the higher one, or one for large letters. Each grows with its text,
/// so long names wrap instead of clipping (NFR-11.1: 48 dp targets).
class _ShortcutGrid extends StatelessWidget {
  const _ShortcutGrid({required this.tiles});

  static const _gap = 10.0;

  final List<_Shortcut> tiles;

  @override
  Widget build(BuildContext context) {
    final perRow = hasRoomBeside(context) ? 2 : 1;
    return Column(
      spacing: _gap,
      children: [
        for (var first = 0; first < tiles.length; first += perRow)
          IntrinsicHeight(
            child: Row(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              spacing: _gap,
              children: [
                for (var column = 0; column < perRow; column++)
                  Expanded(
                    child: first + column < tiles.length
                        ? _ShortcutTile(tiles[first + column])
                        : const SizedBox.shrink(),
                  ),
              ],
            ),
          ),
      ],
    );
  }
}

/// A white card with the picture on amber's tint and the name under it, read as its name.
class _ShortcutTile extends StatelessWidget {
  const _ShortcutTile(this.tile);

  static const _pictureSize = 40.0;

  final _Shortcut tile;

  @override
  Widget build(BuildContext context) {
    final colors = BrandColors.of(context);
    return OutlinedButton(
      style: OutlinedButton.styleFrom(
        alignment: AlignmentDirectional.topStart,
        padding: const EdgeInsets.all(12),
        side: BorderSide(color: colors.hairline),
        shape: const RoundedRectangleBorder(borderRadius: BorderRadius.all(Radius.circular(16))),
      ),
      onPressed: tile.onPressed,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        spacing: 8,
        children: [
          Container(
            width: _pictureSize,
            height: _pictureSize,
            decoration: BoxDecoration(
              color: colors.tile,
              borderRadius: const BorderRadius.all(Radius.circular(10)),
            ),
            child: Icon(tile.icon, size: 24),
          ),
          Text(tile.label, style: Theme.of(context).textTheme.labelMedium),
        ],
      ),
    );
  }
}
