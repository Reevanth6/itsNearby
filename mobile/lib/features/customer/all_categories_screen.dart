import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/api_client.dart';
import '../../core/faults/fault_words.dart';
import '../../core/look/brand_bar.dart';
import '../../l10n/generated/app_localizations.dart';
import 'category_list_screen.dart';
import 'category_search_field.dart';
import 'loaded_tiles.dart';

/// SCR-MC-12 All categories (DEC-011): the clusters that have categories, and a search within
/// categories. Names come from the API in the app language (UX-I18N-03).
// The engine finds the static route builder through its class, so both are marked.
@pragma('vm:entry-point')
class AllCategoriesScreen extends ConsumerWidget {
  const AllCategoriesScreen({super.key});

  /// Pushed with `Navigator.restorablePush`, so Android can bring it back after ending the app
  /// (SRCH-06.1, ST-036 design §13).
  @pragma('vm:entry-point')
  static Route<void> route(BuildContext context, Object? arguments) => MaterialPageRoute(
    settings: const RouteSettings(name: AppScreens.categories),
    builder: (_) => const AllCategoriesScreen(),
  );

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final request = (languageCode: Localizations.localeOf(context).languageCode, shortcuts: false);
    final clusters = ref.watch(clustersProvider(request));

    return Scaffold(
      appBar: const BrandBar(),
      body: RefreshIndicator(
        onRefresh: () => ref.refresh(clustersProvider(request).future),
        child: ListView(
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 16, 16, 0),
              child: PageTitle(strings.allCategories),
            ),
            const CategorySearchField(),
            LoadedTiles(
              items: clusters,
              emptyText: strings.noCategories,
              onRetry: () => ref.invalidate(clustersProvider(request)),
              tileOf: (cluster) => ListTile(
                title: Text(cluster.name),
                trailing: const Icon(Icons.chevron_right),
                onTap: () => openCluster(context, cluster),
              ),
            ),
          ],
        ),
      ),
    );
  }
}
