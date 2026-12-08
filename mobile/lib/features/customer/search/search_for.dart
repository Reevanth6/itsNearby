import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/search/recent_searches.dart';
import '../../../l10n/generated/app_localizations.dart';

/// Searches for [text]: kept in a guest's recent searches on this phone (ENG-02), then Results.
void searchFor(BuildContext context, WidgetRef ref, String text) {
  unawaited(ref.read(recentSearchesProvider.notifier).rememberGuestSearch(text));
  // TODO(R0, ST-035): open Results for text (API-20.1), which records a signed-in user's search.
  ScaffoldMessenger.of(context)
    ..hideCurrentSnackBar()
    ..showSnackBar(SnackBar(content: Text(AppLocalizations.of(context).resultsComingSoon)));
}
