import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';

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
