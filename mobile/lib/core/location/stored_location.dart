import 'dart:convert';

import 'location.dart';
import 'saved_places.dart';

// What the phone keeps about location (LOC-01.8: versioned, on the device only), and the origin a
// search uses from it (LOC-01.9).

/// LOC-01.8 (provisional): a remembered fix older than this may no longer be where the user is.
const staleFixAge = Duration(hours: 24);

const _storageVersion = 1;

class StoredLocation {
  const StoredLocation({
    required this.lastUsed,
    required this.isChosenThisSession,
    required this.savedPlaces,
  });

  /// What a fresh install, or kept data this version can't read, starts from.
  static const nothing = StoredLocation(
    lastUsed: null,
    isChosenThisSession: false,
    savedPlaces: [],
  );

  /// What was kept (LOC-01.8): a later app start shows it as last used. Anything that doesn't fit
  /// this version is dropped. The provisional limits (10 places, 30 characters) are checked when
  /// saving, not here: a build with other limits (an update, a rollback) must not delete the places
  /// the other allowed.
  factory StoredLocation.decode(String? kept) {
    final value = kept == null ? null : _jsonOrNull(kept);
    if (value is! Map<String, dynamic> || value['version'] != _storageVersion) return nothing;
    final places = value['savedPlaces'];
    return StoredLocation(
      lastUsed: Choice.tryParse(value['lastUsed']),
      isChosenThisSession: false,
      savedPlaces: [if (places is List<dynamic>) ...places.map(SavedPlace.tryParse).nonNulls],
    );
  }

  final Choice? lastUsed;

  /// True when [lastUsed] was chosen since the app started rather than remembered.
  final bool isChosenThisSession;

  final List<SavedPlace> savedPlaces;

  /// The JSON kept on this phone; whether it was chosen this session is not kept.
  String encode() => jsonEncode({
    'version': _storageVersion,
    'lastUsed': lastUsed?.toJson(),
    'savedPlaces': [for (final place in savedPlaces) place.toJson()],
  });

  static Object? _jsonOrNull(String kept) {
    try {
      return jsonDecode(kept);
    } on FormatException {
      // Not JSON: start afresh, as for any other value this version can't read.
      return null;
    }
  }
}

/// The origin a search uses now, by LOC-01.9 precedence.
sealed class Origin {
  const Origin();
}

/// Chosen since the app started, or remembered from before ([isLastUsed]).
class ChosenOrigin extends Origin {
  const ChosenOrigin(this.choice, {required this.isLastUsed, required this.isStale});

  final Choice choice;
  final bool isLastUsed;

  /// A remembered fix older than 24 h (LOC-01.8): never refreshed on its own.
  final bool isStale;
}

/// Nothing chosen yet: the Bengaluru centre, with its banner (LOC-01.3).
class DefaultOrigin extends Origin {
  const DefaultOrigin();
}

/// LOC-01.9 on the phone: chosen since the app started, then last used, then the Bengaluru centre.
/// A location in the query text comes first once search parses it (ST-035); the default saved
/// place joins with synced places (ST-072). The phone never uses the IP address (LOC-01.7).
Origin activeOrigin(StoredLocation stored, DateTime now) {
  final lastUsed = stored.lastUsed;
  if (lastUsed == null) return const DefaultOrigin();
  final isStale = lastUsed is CurrentChoice && now.difference(lastUsed.chosenAt) > staleFixAge;
  return ChosenOrigin(lastUsed, isLastUsed: !stored.isChosenThisSession, isStale: isStale);
}

/// The search origin's point. Nothing chosen sends none, for the API's default (LOC-01.3); a chosen
/// Bengaluru centre sends its point, so the search can tell the two apart (LOC-01.9).
GeoPoint? originPoint(Origin origin) => switch (origin) {
  ChosenOrigin(:final choice) => choice.point,
  DefaultOrigin() => null,
};

/// The origin the picker offers to save (LOC-02): a fix inside Bengaluru (LOC-02.1) or a
/// locality, chosen by the user; a saved place is saved already.
Choice? savableChoice(Origin origin) => switch (origin) {
  ChosenOrigin(choice: final LocalityChoice choice) => choice,
  ChosenOrigin(choice: final CurrentChoice choice) when choice.isInServiceRegion == true => choice,
  _ => null,
};
