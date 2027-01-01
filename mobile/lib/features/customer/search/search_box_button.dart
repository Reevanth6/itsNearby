import 'package:material_ui/material_ui.dart';

import '../../../core/look/brand_bar.dart';
import '../../../core/look/brand_colors.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'search_screen.dart';

/// The search box of a page, with what was searched for ([text]) or the hint. Nothing is typed in
/// it: a tap opens the search screen, where suggestions show as the user types (SCR-MC-04), so a
/// screen reader hears a button (WCAG 4.1.2).
class SearchBoxButton extends StatelessWidget {
  const SearchBoxButton({
    super.key,
    this.text = '',
    this.hasSearchEnd = false,
    this.hasClear = false,
  });

  final String text;

  /// Ends in an amber "Search", as on the home (ST-097): part of the same button.
  final bool hasSearchEnd;

  /// Ends in a cross beside [text], which opens the search with nothing typed (ST-097).
  final bool hasClear;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    void openSearch(String startingWith) =>
        Navigator.restorablePush(context, SearchScreen.route, arguments: startingWith);
    if (!hasClear || text.isEmpty) return _box(context, strings, () => openSearch(text));
    return Stack(
      alignment: AlignmentDirectional.centerEnd,
      children: [
        _box(context, strings, () => openSearch(text), end: const SizedBox.square(dimension: 48)),
        IconButton(
          icon: const Icon(Icons.clear),
          tooltip: strings.searchClearText,
          onPressed: () => openSearch(''),
        ),
      ],
    );
  }

  /// The box, with [end] inside it after the words.
  Widget _box(
    BuildContext context,
    AppLocalizations strings,
    VoidCallback openSearch, {
    Widget? end,
  }) {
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
              // The hint and "Search" share a line on a phone 360 dp wide.
              prefixIconConstraints: hasSearchEnd
                  ? const BoxConstraints(minWidth: 40, minHeight: 48)
                  : null,
              // Left out under a text: the box would keep the height of the hint's lines.
              hintText: text.isEmpty ? strings.searchBoxHint : null,
              // Large letters need the whole line for the words.
              suffixIcon: hasSearchEnd && hasRoomBeside(context) ? const _SearchEnd() : end,
            ),
            child: Text(text, maxLines: 2, overflow: TextOverflow.ellipsis),
          ),
        ),
      ),
    );
  }
}

class _SearchEnd extends StatelessWidget {
  const _SearchEnd();

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.all(5),
    child: DecoratedBox(
      decoration: const BoxDecoration(
        color: BrandColors.amber,
        borderRadius: BorderRadius.all(Radius.circular(10)),
      ),
      child: Padding(
        padding: const EdgeInsets.symmetric(horizontal: 12),
        child: Center(
          widthFactor: 1,
          child: Text(
            AppLocalizations.of(context).searchBoxButton,
            style: Theme.of(context).textTheme.labelLarge
                ?.copyWith(color: BrandColors.onAmber, fontWeight: FontWeight.w700),
          ),
        ),
      ),
    ),
  );
}
