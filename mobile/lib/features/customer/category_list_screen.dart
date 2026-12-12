import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/api_client.dart';
import '../../core/search/results_query.dart';
import '../../l10n/generated/app_localizations.dart';
import 'category_search_field.dart';
import 'loaded_tiles.dart';
import 'results/open_results.dart';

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
                onTap: () => openCategory(context, ref, category),
              ),
            ),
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

/// A category with sub-categories opens their list; any other opens Results for it (DEC-011,
/// API-20.1 `categoryId`).
void openCategory(BuildContext context, WidgetRef ref, Category category) {
  if (category.hasChildren) {
    Navigator.of(context)
        .push(MaterialPageRoute<void>(builder: (_) => CategoryListScreen.children(category)));
    return;
  }
  unawaited(
    openResults(
      context,
      ref,
      category: SearchCategory(id: category.id, name: category.name),
    ),
  );
}
