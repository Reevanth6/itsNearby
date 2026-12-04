import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/api_client.dart';
import '../../l10n/generated/app_localizations.dart';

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

/// A cluster's categories, a category's sub-categories, or a search within categories (SCR-MC-12).
/// A category with sub-categories opens their list; any other opens Results (DEC-011).
class CategoryListScreen extends ConsumerWidget {
  /// The root categories of [cluster].
  CategoryListScreen.cluster(Cluster cluster, {super.key})
    : _name = cluster.name,
      scope = cluster.code,
      parentId = null,
      isSearch = false;

  /// The sub-categories of [parent].
  CategoryListScreen.children(Category parent, {super.key})
    : _name = parent.name,
      scope = parent.cluster,
      parentId = parent.id,
      isSearch = false;

  /// The categories matching [query] at any depth, within [scope] when it is set.
  const CategoryListScreen.search(String query, {this.scope, super.key})
    : _name = query,
      parentId = null,
      isSearch = true;

  /// The cluster or category name, or the search text.
  final String _name;

  /// The cluster this list belongs to: a search started here stays within it.
  final String? scope;
  final String? parentId;
  final bool isSearch;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final request = (
      languageCode: Localizations.localeOf(context).languageCode,
      // The API takes a cluster with a search or alone, never with a parent.
      cluster: parentId == null ? scope : null,
      parentId: parentId,
      q: isSearch ? _name : null,
    );
    final categories = ref.watch(categoriesProvider(request));

    return Scaffold(
      appBar: AppBar(title: Text(isSearch ? strings.categoriesMatching(_name) : _name)),
      body: RefreshIndicator(
        onRefresh: () => ref.refresh(categoriesProvider(request).future),
        child: ListView(
          children: [
            CategorySearchField(scope: scope, initialQuery: isSearch ? _name : null),
            LoadedTiles(
              items: categories,
              emptyText: isSearch ? strings.noCategoryMatch(_name) : strings.noCategories,
              onRetry: () => ref.invalidate(categoriesProvider(request)),
              tileOf: (category) => ListTile(
                title: Text(category.name),
                trailing: category.hasChildren ? const Icon(Icons.chevron_right) : null,
                onTap: () => openCategory(context, category),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

/// Search within categories (SCR-MC-12): opens the matches, within [scope] when it is set.
class CategorySearchField extends StatelessWidget {
  const CategorySearchField({super.key, this.scope, this.initialQuery});

  final String? scope;
  final String? initialQuery;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Padding(
      padding: const EdgeInsets.all(16),
      child: TextFormField(
        initialValue: initialQuery,
        textInputAction: TextInputAction.search,
        inputFormatters: [LengthLimitingTextInputFormatter(maxCategoryQueryLength)],
        decoration: InputDecoration(
          prefixIcon: const Icon(Icons.search),
          labelText: strings.searchCategories,
          border: const OutlineInputBorder(),
        ),
        onFieldSubmitted: (text) {
          final query = text.trim();
          if (query.isEmpty) return;
          Navigator.of(context).push(
            MaterialPageRoute<void>(builder: (_) => CategoryListScreen.search(query, scope: scope)),
          );
        },
      ),
    );
  }
}

/// A loaded list as tiles, a spinner while it loads, or the error with a one-tap retry, not only
/// pull-to-refresh (WCAG 2.1 AA 2.5.1).
class LoadedTiles<T> extends StatelessWidget {
  const LoadedTiles({
    super.key,
    required this.items,
    required this.emptyText,
    required this.onRetry,
    required this.tileOf,
  });

  final AsyncValue<List<T>> items;
  final String emptyText;
  final VoidCallback onRetry;
  final Widget Function(T item) tileOf;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return items.when(
      data: (loaded) => loaded.isEmpty
          ? Padding(padding: const EdgeInsets.all(16), child: Text(emptyText))
          : Column(children: [for (final item in loaded) tileOf(item)]),
      loading: () => const Padding(
        padding: EdgeInsets.all(16),
        child: Center(child: CircularProgressIndicator()),
      ),
      error: (_, _) => Padding(
        padding: const EdgeInsets.symmetric(horizontal: 16),
        child: Row(
          children: [
            Expanded(child: Text(strings.categoriesUnavailable)),
            TextButton(onPressed: onRetry, child: Text(strings.tryAgain)),
          ],
        ),
      ),
    );
  }
}

/// Opens a cluster's categories (home shortcut or All categories).
void openCluster(BuildContext context, Cluster cluster) {
  Navigator.of(context)
      .push(MaterialPageRoute<void>(builder: (_) => CategoryListScreen.cluster(cluster)));
}

/// A category with sub-categories opens their list; any other opens Results for it (DEC-011).
void openCategory(BuildContext context, Category category) {
  if (category.hasChildren) {
    Navigator.of(context)
        .push(MaterialPageRoute<void>(builder: (_) => CategoryListScreen.children(category)));
    return;
  }
  // TODO(R0, ST-035): open Results filtered to category.id (API-20.1 categoryId).
  ScaffoldMessenger.of(context)
      .showSnackBar(SnackBar(content: Text(AppLocalizations.of(context).resultsComingSoon)));
}
