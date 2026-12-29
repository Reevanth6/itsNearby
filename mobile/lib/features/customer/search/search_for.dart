import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/search/recent_searches.dart';
import '../../../core/search/results_query.dart';
import '../results/open_results.dart';

/// Searches for [text]: kept in a guest's recent searches on this phone (ENG-02), then Results
/// (API-20.1), which records a signed-in user's search. With [isPlaceOff] the place the words name
/// is left out, so the search starts from the chip's area (DEC-026 item 4).
void searchFor(BuildContext context, WidgetRef ref, String text, {bool isPlaceOff = false}) {
  unawaited(ref.read(recentSearchesProvider.notifier).rememberGuestSearch(text));
  unawaited(openResults(context, ref, text: text, queryPlace: isPlaceOff ? queryPlaceOff : null));
}
