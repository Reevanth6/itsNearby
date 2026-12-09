import 'dart:async';

import 'package:itsnearby/core/search/recent_searches.dart';

/// A guest's kept recent searches in memory. [readFailure] / [writeFailure], when set, are thrown
/// as the Keystore would; [heldRead] holds reads back until it completes.
class FakeRecentSearchStore implements RecentSearchStore {
  FakeRecentSearchStore({this.kept});

  /// A store already holding [texts], newest first, as a guest's earlier searches.
  FakeRecentSearchStore.holding(List<String> texts)
    : kept = encodeRecentSearches([
        for (final (index, text) in texts.indexed)
          RecentSearch(text: text, searchedAt: DateTime.utc(2026, 12, 7, 9, 59 - index)),
      ]);

  String? kept;
  final writes = <String>[];
  Object? readFailure;
  Object? writeFailure;
  Completer<void>? heldRead;

  @override
  Future<String?> read() async {
    await heldRead?.future;
    final failure = readFailure;
    if (failure != null) throw failure;
    return kept;
  }

  @override
  Future<void> write(String kept) async {
    final failure = writeFailure;
    if (failure != null) throw failure;
    writes.add(kept);
    this.kept = kept;
  }

  /// The texts kept, newest first.
  List<String> get texts => [for (final recent in decodeRecentSearches(kept)) recent.text];
}
