import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/faults/fault_words.dart';
import '../../../core/look/brand_bar.dart';
import '../../../core/look/header_panel.dart';
import '../../../core/search/search_suggestions.dart';
import '../../../core/utf16_length_limiting_formatter.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'search_for.dart';
import 'suggestion_list.dart';

/// SCR-MC-04 search input: suggestions as the user types (API-20.2, SRCH-01.2), grouped, with "Did
/// you mean" when nothing completes the text, and the recent searches while it is empty (ENG-02).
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
      appBar: const BrandBar(),
      body: Column(
        children: [
          HeaderPanel(
            child: Padding(
              padding: const EdgeInsets.fromLTRB(16, 8, 16, 12),
              child: TextField(
                controller: _controller,
                autofocus: true,
                textInputAction: TextInputAction.search,
                // The API counts UTF-16 code units, not characters (API-20.1).
                inputFormatters: const [
                  Utf16LengthLimitingTextInputFormatter(maxSearchQueryLength),
                ],
                decoration: InputDecoration(
                  prefixIcon: const Icon(Icons.search),
                  hintText: strings.searchHint,
                  suffixIcon: typed.isEmpty
                      ? null
                      : IconButton(
                          icon: const Icon(Icons.clear),
                          tooltip: strings.searchClearText,
                          onPressed: _clearText,
                        ),
                ),
                onChanged: _onChanged,
                onSubmitted: _search,
              ),
            ),
          ),
          Expanded(
            child: SuggestionList(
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
}
