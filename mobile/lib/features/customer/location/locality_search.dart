import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/browser.dart';
import '../../../core/location/location.dart';
import '../../../core/location/location_api.dart';
import '../../../core/notice_text.dart';
import '../../../core/utf16_length_limiting_formatter.dart';
import '../../../l10n/generated/app_localizations.dart';

/// A shorter text matches too much to help.
const minLocalityQueryLength = 2;

/// Searches start once typing pauses this long, not on every key.
const localitySearchDebounce = Duration(milliseconds: 250);

// The ODbL asks for this credit wherever OSM names show (ST-021).
final _osmCopyright = Uri.parse('https://www.openstreetmap.org/copyright');

/// Locality search (LOC-01, API-20.7) as the user types; a search typed past is cancelled. A
/// failed search says the area can go in the search text instead (SCR-MC-02).
class LocalitySearch extends StatefulWidget {
  const LocalitySearch({super.key, required this.focusNode, required this.onChoose});

  final FocusNode focusNode;
  final ValueChanged<Locality> onChoose;

  @override
  State<LocalitySearch> createState() => _LocalitySearchState();
}

class _LocalitySearchState extends State<LocalitySearch> {
  Timer? _debounce;
  var _query = '';

  @override
  void dispose() {
    _debounce?.cancel();
    super.dispose();
  }

  void _onChanged(String text) {
    _debounce?.cancel();
    _debounce = Timer(localitySearchDebounce, () => setState(() => _query = text.trim()));
  }

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        TextField(
          focusNode: widget.focusNode,
          textInputAction: TextInputAction.search,
          // The API counts UTF-16 code units, not characters (DEC-010, D013).
          inputFormatters: const [Utf16LengthLimitingTextInputFormatter(maxLocalityQueryLength)],
          decoration: InputDecoration(
            prefixIcon: const Icon(Icons.search),
            labelText: strings.locationSearch,
            border: const OutlineInputBorder(),
          ),
          onChanged: _onChanged,
        ),
        if (_query.length >= minLocalityQueryLength)
          _LocalityResults(
            query: (text: _query, languageCode: Localizations.localeOf(context).languageCode),
            onChoose: widget.onChoose,
          ),
      ],
    );
  }
}

class _LocalityResults extends ConsumerWidget {
  const _LocalityResults({required this.query, required this.onChoose});

  final LocalityQuery query;
  final ValueChanged<Locality> onChoose;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    return ref
        .watch(localitiesProvider(query))
        .when(
          data: (localities) => localities.isEmpty
              ? NoticeText(strings.locationNoMatch(query.text), isError: false)
              : Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    for (final locality in localities)
                      ListTile(
                        title: Text(locality.name),
                        // DEC-014: the area tells same-named localities apart.
                        subtitle: locality.area == null ? null : Text(locality.area!),
                        onTap: () => onChoose(locality),
                      ),
                    TextButton(
                      onPressed: () => openInBrowser(context, _osmCopyright),
                      child: Text(strings.locationOsm),
                    ),
                  ],
                ),
          loading: () => const LinearProgressIndicator(),
          error: (_, _) => NoticeText(strings.locationSearchFailed),
        );
  }
}
