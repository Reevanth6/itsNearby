import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/search/recent_searches.dart';
import '../../../core/search/search_suggestions.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'search_for.dart';

/// The recent searches on the home (SCR-MC-03, ENG-02): the newest 5, each searching again when
/// chosen, and a button that clears them all. Hidden while there are none.
class RecentSearchesSection extends ConsumerWidget {
  const RecentSearchesSection({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final recents = ref.watch(recentSearchListProvider);
    if (recents.isEmpty) return const SizedBox.shrink();
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        const SizedBox(height: 16),
        Semantics(
          header: true,
          child: Text(strings.searchRecentTitle, style: Theme.of(context).textTheme.titleMedium),
        ),
        for (final recent in recents.take(recentSearchesShown))
          ListTile(
            contentPadding: EdgeInsets.zero,
            leading: const Icon(Icons.history),
            title: Text(recent.text, locale: Locale(languageCodeOfText(recent.text))),
            onTap: () => searchFor(context, ref, recent.text),
          ),
        TextButton(onPressed: () => _clear(context, ref), child: Text(strings.searchRecentClear)),
      ],
    );
  }

  /// A failure is said in a snack bar, which screen readers announce; the list stays, so the
  /// button can be tried again.
  static Future<void> _clear(BuildContext context, WidgetRef ref) async {
    final messenger = ScaffoldMessenger.of(context);
    final failed = Text(AppLocalizations.of(context).searchRecentClearFailed);
    try {
      await ref.read(recentSearchesProvider.notifier).clear();
    } on ApiProblem {
      messenger.showSnackBar(SnackBar(content: failed));
    }
  }
}
