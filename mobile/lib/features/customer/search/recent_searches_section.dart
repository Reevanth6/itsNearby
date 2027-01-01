import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/look/brand_colors.dart';
import '../../../core/search/recent_searches.dart';
import '../../../core/search/search_suggestions.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'search_for.dart';

/// The recent searches on the home and on the search screen before anything is typed (SCR-MC-03,
/// SCR-MC-04, ENG-02): the newest 5, each searching again when chosen and with an × that removes
/// it, and a button that clears them all. Hidden while there are none.
class RecentSearchesSection extends ConsumerWidget {
  const RecentSearchesSection({super.key, this.onChoose});

  /// What choosing one does; searches it when null.
  final ValueChanged<String>? onChoose;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final recents = ref.watch(recentSearchListProvider);
    if (recents.isEmpty) return const SizedBox.shrink();
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        const SizedBox(height: 16),
        Row(
          children: [
            Expanded(
              child: Semantics(
                header: true,
                child: Text(
                  strings.searchRecentTitle,
                  style: Theme.of(context).textTheme.titleMedium,
                ),
              ),
            ),
            TextButton(
              style: TextButton.styleFrom(padding: const EdgeInsets.symmetric(horizontal: 4)),
              onPressed: () => _change(
                context,
                () => ref.read(recentSearchesProvider.notifier).clear(),
                failed: strings.searchRecentClearFailed,
              ),
              child: Text(
                strings.searchRecentClearShort,
                semanticsLabel: strings.searchRecentClear,
              ),
            ),
          ],
        ),
        Card(
          margin: EdgeInsets.zero,
          clipBehavior: Clip.antiAlias,
          child: Column(
            children: [
              for (final (index, recent) in recents.take(recentSearchesShown).indexed) ...[
                if (index > 0) Divider(height: 1, color: BrandColors.of(context).hairline),
                _tile(context, ref, recent),
              ],
            ],
          ),
        ),
      ],
    );
  }

  Widget _tile(BuildContext context, WidgetRef ref, RecentSearch recent) {
    final strings = AppLocalizations.of(context);
    return ListTile(
      contentPadding: const EdgeInsetsDirectional.only(start: 14, end: 4),
      leading: const Icon(Icons.history),
      title: Text(recent.text, locale: Locale(languageCodeOfText(recent.text))),
      trailing: IconButton(
        icon: const Icon(Icons.close),
        tooltip: strings.searchRecentRemove(recent.text),
        onPressed: () => _change(
          context,
          () => ref.read(recentSearchesProvider.notifier).remove(recent),
          failed: strings.searchRecentRemoveFailed,
        ),
      ),
      onTap: () => switch (onChoose) {
        null => searchFor(context, ref, recent.text),
        final choose => choose(recent.text),
      },
    );
  }

  /// A failure is said in a snack bar, which screen readers announce; the list stays, so the
  /// button can be tried again.
  static Future<void> _change(
    BuildContext context,
    Future<void> Function() change, {
    required String failed,
  }) async {
    final messenger = ScaffoldMessenger.of(context);
    try {
      await change();
    } on ApiProblem {
      messenger.showSnackBar(SnackBar(content: Text(failed)));
    }
  }
}
