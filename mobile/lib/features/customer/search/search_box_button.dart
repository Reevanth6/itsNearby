import 'package:material_ui/material_ui.dart';

import '../../../l10n/generated/app_localizations.dart';
import 'search_screen.dart';

/// The search box of a page, with what was searched for ([text]) or the hint. Nothing is typed in
/// it: a tap opens the search screen, where suggestions show as the user types (SCR-MC-04), so a
/// screen reader hears a button (WCAG 4.1.2).
class SearchBoxButton extends StatelessWidget {
  const SearchBoxButton({super.key, this.text = ''});

  final String text;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    void openSearch() => Navigator.restorablePush(context, SearchScreen.route, arguments: text);
    return Semantics(
      button: true,
      label: text.isEmpty ? strings.searchHint : '$text, ${strings.searchHint}',
      onTap: openSearch,
      excludeSemantics: true,
      child: GestureDetector(
        behavior: HitTestBehavior.opaque,
        onTap: openSearch,
        // The box itself takes no focus and no key.
        child: IgnorePointer(
          child: InputDecorator(
            isEmpty: text.isEmpty,
            decoration: InputDecoration(
              prefixIcon: const Icon(Icons.search),
              // Left out under a text: the box would keep the height of the hint's lines.
              hintText: text.isEmpty ? strings.searchHint : null,
            ),
            child: Text(text, maxLines: 2, overflow: TextOverflow.ellipsis),
          ),
        ),
      ),
    );
  }
}
