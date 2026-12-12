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
  /// this version is dropped. The limits, 10 places (provisional) and 40 characters (DEC-015), are
  /// checked when saving, not here: a build with other limits (an update, a rollback) must not
  /// delete the places the other allowed.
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

/// The area the phone's IP address is in (LOC-01.7), while nothing is chosen (owner, DEC-016).
class ApproximateOrigin extends Origin {
  const ApproximateOrigin(this.area);

  final ApproximateArea area;
}

/// Nothing known: there is no default (owner, DEC-016), so the chip asks for an area and a search
/// asks for one first (ST-036).
class NoOrigin extends Origin {
  const NoOrigin();
}

/// LOC-01.9 on the phone: chosen since the app started, then last used, then the [approximate] area
/// from the IP; any choice overrides it (DEC-016). A location in the query text comes first once
/// search parses it (ST-036); the default saved place joins with synced places (ST-072).
Origin activeOrigin(StoredLocation stored, ApproximateArea? approximate, DateTime now) {
  final lastUsed = stored.lastUsed;
  if (lastUsed == null) {
    return approximate == null ? const NoOrigin() : ApproximateOrigin(approximate);
  }
  final isStale = lastUsed is CurrentChoice && now.difference(lastUsed.chosenAt) > staleFixAge;
  return ChosenOrigin(lastUsed, isLastUsed: !stored.isChosenThisSession, isStale: isStale);
}

/// LOC-01.7: the approximate area is asked for only while nothing is chosen or remembered, as any
/// choice overrides it (DEC-016). Kept next to [activeOrigin], whose precedence it follows.
bool needsApproximateArea(StoredLocation stored) => stored.lastUsed == null;

/// The search origin's point, or null when nothing is known (DEC-016). The approximate area is sent
/// as its centroid's point, never as its locality id, so nothing names the IP's area in a search
/// history (LOC-01.7, as the web: DEC-026 item 3; the API doesn't resolve the IP itself).
GeoPoint? originPoint(Origin origin) => switch (origin) {
  ChosenOrigin(:final choice) => choice.point,
  ApproximateOrigin(:final area) => GeoPoint.rounded(
    area.locality.centroid.lat,
    area.locality.centroid.lon,
  ),
  NoOrigin() => null,
};

/// The origin the picker offers to save (LOC-02): a fix inside Bengaluru (LOC-02.1) or a
/// locality, chosen by the user; a saved place is saved already.
Choice? savableChoice(Origin origin) => switch (origin) {
  ChosenOrigin(choice: final LocalityChoice choice) => choice,
  ChosenOrigin(choice: final CurrentChoice choice) when choice.isInServiceRegion == true => choice,
  _ => null,
};
