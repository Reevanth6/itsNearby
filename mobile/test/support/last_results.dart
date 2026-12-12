import 'dart:async';

import 'package:itsnearby/core/search/last_results.dart';

/// A phone's kept results in memory, with what was written and failures to throw.
class FakeLastResultsStore implements LastResultsStore {
  FakeLastResultsStore({this.kept});

  String? kept;
  final writes = <String>[];
  Object? readFailure;
  Object? writeFailure;

  /// Holds the next write until completed, to order it against other operations.
  Completer<void>? heldWrite;

  @override
  Future<String?> read() async {
    final failure = readFailure;
    if (failure != null) throw failure;
    return kept;
  }

  @override
  Future<void> write(String kept) async {
    await heldWrite?.future;
    final failure = writeFailure;
    if (failure != null) throw failure;
    writes.add(kept);
    this.kept = kept;
  }

  /// The searches kept, newest first.
  List<KeptSearch> get searches => decodeKeptSearches(kept);
}
