import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/api_client.dart';
import '../../l10n/generated/app_localizations.dart';
import 'category_list_screen.dart';
import 'category_search_field.dart';
import 'loaded_tiles.dart';

/// SCR-MC-12 All categories (DEC-011): the clusters that have categories, and a search within
/// categories. Names come from the API in the app language (UX-I18N-03).
class AllCategoriesScreen extends ConsumerWidget {
  const AllCategoriesScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final request = (languageCode: Localizations.localeOf(context).languageCode, shortcuts: false);
    final clusters = ref.watch(clustersProvider(request));

    return Scaffold(
      appBar: AppBar(title: Text(strings.allCategories)),
      body: RefreshIndicator(
        onRefresh: () => ref.refresh(clustersProvider(request).future),
        child: ListView(
          children: [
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
