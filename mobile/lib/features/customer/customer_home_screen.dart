import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/api_client.dart';
import '../../core/app_mode.dart';

/// SCR-MC-03 unified home (D009): search first, then category shortcuts.
class CustomerHomeScreen extends ConsumerWidget {
  const CustomerHomeScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final lang = Localizations.localeOf(context).languageCode == 'kn' ? 'kn' : 'en';
    final categories = ref.watch(categoriesProvider(lang));
    final hasProviderAccess = ref.watch(hasProviderAccessProvider);

    return Scaffold(
      appBar: AppBar(
        title: const Text('itsNearby'),
        actions: [
          if (hasProviderAccess)
            TextButton(
              onPressed: () => ref.read(appModeProvider.notifier).state = AppMode.provider,
              child: const Text('Provider mode'),
            ),
        ],
      ),
      body: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          const TextField(
            decoration: InputDecoration(
              prefixIcon: Icon(Icons.search),
              hintText: 'Search a product, service or shop',
              border: OutlineInputBorder(),
            ),
          ),
          const SizedBox(height: 24),
          Text('Browse categories', style: Theme.of(context).textTheme.titleMedium),
          const SizedBox(height: 8),
          categories.when(
            data: (items) => Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [for (final c in items) ActionChip(label: Text(c.name), onPressed: () {})],
            ),
            loading: () => const Center(child: CircularProgressIndicator()),
            error: (_, __) => const Text('Could not load categories. Is the API running?'),
          ),
        ],
      ),
    );
  }
}
