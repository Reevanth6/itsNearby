import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/api_client.dart';
import '../../core/app_mode.dart';
import '../../l10n/generated/app_localizations.dart';

/// SCR-MC-03 unified home (D009): search first, then category shortcuts.
class CustomerHomeScreen extends ConsumerWidget {
  const CustomerHomeScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final languageCode = Localizations.localeOf(context).languageCode;
    final categories = ref.watch(categoriesProvider(languageCode));
    final hasProviderAccess = ref.watch(hasProviderAccessProvider);

    return Scaffold(
      appBar: AppBar(
        title: Text(strings.appName),
        actions: [
          if (hasProviderAccess)
            TextButton(
              onPressed: () => ref.read(appModeProvider.notifier).switchToProvider(),
              child: Text(strings.providerMode),
            ),
        ],
      ),
      body: RefreshIndicator(
        onRefresh: () => ref.refresh(categoriesProvider(languageCode).future),
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            TextField(
              decoration: InputDecoration(
                prefixIcon: const Icon(Icons.search),
                hintText: strings.searchHint,
                border: const OutlineInputBorder(),
              ),
            ),
            const SizedBox(height: 24),
            Text(strings.browseCategories, style: Theme.of(context).textTheme.titleMedium),
            const SizedBox(height: 8),
            categories.when(
              data: (items) => items.isEmpty
                  ? Text(strings.noCategories)
                  : Wrap(
                      spacing: 8,
                      runSpacing: 8,
                      children: [
                        // TODO(R0, ST-035): open the category's search results.
                        for (final category in items)
                          ActionChip(label: Text(category.name), onPressed: () {}),
                      ],
                    ),
              loading: () => const Center(child: CircularProgressIndicator()),
              // A button, not only pull-to-refresh: one tap must be enough to retry (WCAG 2.1 AA 2.5.1).
              error: (_, _) => Row(
                children: [
                  Expanded(child: Text(strings.categoriesUnavailable)),
                  TextButton(
                    onPressed: () => ref.invalidate(categoriesProvider(languageCode)),
                    child: Text(strings.tryAgain),
                  ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}
