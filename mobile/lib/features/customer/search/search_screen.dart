import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/faults/fault_words.dart';
import '../../../core/look/header_panel.dart';
import '../../../core/search/search_suggestions.dart';
import '../../../core/utf16_length_limiting_formatter.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../category_shortcuts.dart';
import 'recent_searches_section.dart';
import 'search_for.dart';
import 'suggestion_list.dart';

/// SCR-MC-04 search input: suggestions as the user types (API-20.2, SRCH-01.2), grouped, with "Did
/// you mean" when nothing completes the text; before typing, the recent searches (ENG-02) and the
/// categories (ST-097).
// The engine finds the static route builder through its class, so both are marked.
@pragma('vm:entry-point')
class SearchScreen extends ConsumerStatefulWidget {
  const SearchScreen({super.key, this.initialText = ''});

  /// What was searched for on the page it is opened from, to change; empty on the home.
  final String initialText;

  /// Pushed with `Navigator.restorablePush`, so Android can bring it back after ending the app
  /// (SRCH-06.1, ST-036 design §13). [arguments] is the text to start with, if any.
  @pragma('vm:entry-point')
  static Route<void> route(BuildContext context, Object? arguments) => MaterialPageRoute(
    settings: const RouteSettings(name: AppScreens.search),
    builder: (_) => SearchScreen(initialText: arguments is String ? arguments : ''),
  );

  @override
  ConsumerState<SearchScreen> createState() => _SearchScreenState();
}

class _SearchScreenState extends ConsumerState<SearchScreen> {
  late final _controller = TextEditingController(text: widget.initialText);
  Timer? _delay;

  /// The text suggestions were asked for, once typing paused.
  late var _asked = widget.initialText;

  @override
  void dispose() {
    _delay?.cancel();
    _controller.dispose();
    super.dispose();
  }

  void _onChanged(String text) {
    _delay?.cancel();
    _delay = Timer(suggestionDelay, () => setState(() => _asked = text.trim()));
    // At once, not after the pause: suggestions for older text hide and the clear button shows.
    setState(() {});
  }

  void _clearText() {
    _controller.clear();
    _onChanged('');
  }

  void _search(String text, {bool isPlaceOff = false}) {
    final searched = text.trim();
    if (searched.isEmpty) return;
    _delay?.cancel();
    _controller.value = TextEditingValue(
      text: searched,
      selection: TextSelection.collapsed(offset: searched.length),
    );
    setState(() => _asked = searched);
    searchFor(context, ref, searched, isPlaceOff: isPlaceOff);
  }

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final typed = _controller.text.trim();
    return Scaffold(
      // Only the status bar's place: the box stands beside Back, and grows with the letters,
      // which a bar's title doesn't.
      appBar: AppBar(toolbarHeight: 0, automaticallyImplyLeading: false, shape: const Border()),
      body: Column(
        children: [
          HeaderPanel(
            child: Padding(
              padding: const EdgeInsetsDirectional.fromSTEB(4, 8, 16, 12),
              child: Row(
                spacing: 4,
                children: [
                  const BackButton(),
                  Expanded(child: _box(strings, hasText: typed.isNotEmpty)),
                ],
              ),
            ),
          ),
          Expanded(
            child: typed.isEmpty
                ? _BeforeTyping(onChoose: _search)
                : SuggestionList(
                    typed: typed,
                    asked: _asked,
                    onChoose: _search,
                    onUseMyLocation: () => _search(typed, isPlaceOff: true),
                  ),
          ),
        ],
      ),
    );
  }

  Widget _box(AppLocalizations strings, {required bool hasText}) => TextField(
    controller: _controller,
    autofocus: true,
    textInputAction: TextInputAction.search,
    // The API counts UTF-16 code units, not characters (API-20.1).
    inputFormatters: const [Utf16LengthLimitingTextInputFormatter(maxSearchQueryLength)],
    decoration: InputDecoration(
      prefixIcon: const Icon(Icons.search),
      hintText: strings.searchBoxHint,
      // For large letters: a hint is cut at one line unless told (BUG-060).
      hintMaxLines: 3,
      suffixIcon: hasText
          ? IconButton(
              icon: const Icon(Icons.clear),
              tooltip: strings.searchClearText,
              onPressed: _clearText,
            )
          : null,
    ),
    onChanged: _onChanged,
    onSubmitted: _search,
  );
}

/// Somewhere to start, instead of an empty page (UX-54).
class _BeforeTyping extends StatelessWidget {
  const _BeforeTyping({required this.onChoose});

  final ValueChanged<String> onChoose;

  @override
  Widget build(BuildContext context) => ListView(
    padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
    children: [
      RecentSearchesSection(onChoose: onChoose),
      const CategoryShortcuts(),
    ],
  );
}
