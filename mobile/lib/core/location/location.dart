import 'dart:convert';
import 'dart:math';

// Where searches start from (LOC-01, ST-024). What the user chooses stays on this phone (LOC-01.8,
// LOC-02 for guests, ARC-07.2) and leaves it only as a search origin.

/// LOC-01.3 (provisional): the origin when nothing else is known.
const bengaluruCentre = GeoPoint(12.9716, 77.5946);

/// SCR-MC-02 (LOC-01.4): a fix less accurate than this is shown as "Approximate location".
const approximateFixMetres = 1000.0;

/// LOC-01.8 (provisional): a remembered fix older than this may no longer be where the user is.
const staleFixAge = Duration(hours: 24);

/// LOC-02.1 (provisional): saved places per user, Home and Work included.
const maxSavedPlaces = 10;

/// SCR-MC-02 (provisional): an Other place's name is 1–30 characters, counted in UTF-16 code units
/// like the web, after trimming.
const maxPlaceNameLength = 30;

// 3 decimal places is about 100 m: enough for a search origin, too coarse to pinpoint a home.
const _keptDecimalPlaces = 3;

const _storageVersion = 1;

class GeoPoint {
  const GeoPoint(this.lat, this.lon);

  /// Rounded to 3 decimal places, as every point is before it is kept or sent (LOC-01.4).
  factory GeoPoint.rounded(double lat, double lon) => GeoPoint(_round(lat), _round(lon));

  final double lat;
  final double lon;

  static GeoPoint? tryParse(Object? json) => switch (json) {
    {'lat': final num lat, 'lon': final num lon} when lat.isFinite && lon.isFinite => GeoPoint(
      lat.toDouble(),
      lon.toDouble(),
    ),
    _ => null,
  };

  Map<String, Object?> toJson() => {'lat': lat, 'lon': lon};

  @override
  bool operator ==(Object other) => other is GeoPoint && other.lat == lat && other.lon == lon;

  @override
  int get hashCode => Object.hash(lat, lon);

  @override
  String toString() => 'GeoPoint($lat, $lon)';

  static double _round(double degrees) {
    final scale = pow(10, _keptDecimalPlaces);
    return (degrees * scale).round() / scale;
  }
}

/// API-20.7 item (DEC-014): [area] tells same-named localities apart.
class Locality {
  const Locality({required this.id, required this.name, required this.centroid, this.area});

  factory Locality.fromJson(Map<String, dynamic> json) => Locality(
    id: json['id'] as String,
    name: json['name'] as String,
    centroid:
        GeoPoint.tryParse(json['centroid']) ?? (throw FormatException('No centroid', json['id'])),
    area: json['area'] as String?,
  );

  final String id;
  final String name;
  final GeoPoint centroid;
  final String? area;
}

/// LOC-02.1 `label` (API-30.1, `engagement.saved_locations.label`).
enum SavedLocationLabel { home, work, other }

/// LOC-02.1: Home and Work are named by their label; an Other place needs a [customName]. The API
/// names (API-30.1) are kept, so ST-072 can send these places to `POST /v1/me/sync` as they are.
class PlaceName {
  const PlaceName.home() : label = SavedLocationLabel.home, customName = null;

  const PlaceName.work() : label = SavedLocationLabel.work, customName = null;

  const PlaceName.other(String this.customName) : label = SavedLocationLabel.other;

  final SavedLocationLabel label;

  /// Set for an Other place only.
  final String? customName;

  static PlaceName? tryParse(Object? json) => switch (json) {
    {'label': 'HOME', 'customName': null} => const PlaceName.home(),
    {'label': 'WORK', 'customName': null} => const PlaceName.work(),
    // An Other place needs a name to be shown by (LOC-02.1).
    {'label': 'OTHER', 'customName': final String customName} when customName.trim().isNotEmpty =>
      PlaceName.other(customName),
    _ => null,
  };

  Map<String, Object?> toJson() => {'label': label.name.toUpperCase(), 'customName': customName};
}

/// LOC-01.8: an origin the user chose, as kept on this phone; the chip names its source.
sealed class Choice {
  const Choice({required this.point, required this.localityId, required this.chosenAt});

  /// Rounded to 3 decimal places before it is kept or sent.
  final GeoPoint point;
  final String? localityId;
  final DateTime chosenAt;

  /// What was kept, or null when it doesn't fit this version: kept data is never trusted.
  static Choice? tryParse(Object? json) {
    if (json is! Map<String, dynamic>) return null;
    final point = GeoPoint.tryParse(json['point']);
    final localityId = json['localityId'];
    final chosenAt = switch (json['chosenAt']) {
      final String text => DateTime.tryParse(text),
      _ => null,
    };
    if (point == null || localityId is! String? || chosenAt == null) return null;
    return switch (json) {
      {
        'source': 'CURRENT',
        'isApproximate': final bool isApproximate,
        'isInServiceRegion': final bool? isInServiceRegion,
      } =>
        CurrentChoice(
          point: point,
          localityId: localityId,
          chosenAt: chosenAt,
          isApproximate: isApproximate,
          isInServiceRegion: isInServiceRegion,
        ),
      {'source': 'LOCALITY', 'label': final String label} => LocalityChoice(
        point: point,
        localityId: localityId,
        chosenAt: chosenAt,
        label: label,
      ),
      {'source': 'SAVED', 'place': final Object? place} => switch (PlaceName.tryParse(place)) {
        final PlaceName name => SavedChoice(
          point: point,
          localityId: localityId,
          chosenAt: chosenAt,
          place: name,
        ),
        null => null,
      },
      {'source': 'CENTRE'} => CentreChoice(chosenAt: chosenAt),
      _ => null,
    };
  }

  Map<String, Object?> toJson() => {
    'point': point.toJson(),
    'localityId': localityId,
    'chosenAt': chosenAt.toUtc().toIso8601String(),
  };
}

/// A one-shot fix from "Use current location" (LOC-01.1).
class CurrentChoice extends Choice {
  const CurrentChoice({
    required super.point,
    required super.localityId,
    required super.chosenAt,
    required this.isApproximate,
    required this.isInServiceRegion,
  });

  /// The fix was less accurate than 1 km.
  final bool isApproximate;

  /// False outside Bengaluru (LOC-01.6), where searching is still allowed; null when reverse
  /// geocoding failed, so it is neither called outside nor saved (LOC-02.1).
  final bool? isInServiceRegion;

  @override
  Map<String, Object?> toJson() => {
    'source': 'CURRENT',
    ...super.toJson(),
    'isApproximate': isApproximate,
    'isInServiceRegion': isInServiceRegion,
  };
}

/// A locality from the area search (LOC-01.5), named in the language it was chosen in.
class LocalityChoice extends Choice {
  const LocalityChoice({
    required super.point,
    required super.localityId,
    required super.chosenAt,
    required this.label,
  });

  LocalityChoice.from(Locality locality, {required super.chosenAt})
    : label = locality.name,
      super(
        point: GeoPoint.rounded(locality.centroid.lat, locality.centroid.lon),
        localityId: locality.id,
      );

  final String label;

  @override
  Map<String, Object?> toJson() => {'source': 'LOCALITY', ...super.toJson(), 'label': label};
}

/// A saved place (LOC-02); choosing it leaves the others as they are (AC-LOC-02).
class SavedChoice extends Choice {
  const SavedChoice({
    required super.point,
    required super.localityId,
    required super.chosenAt,
    required this.place,
  });

  SavedChoice.from(SavedPlace saved, {required super.chosenAt})
    : place = saved.name,
      super(point: saved.point, localityId: saved.localityId);

  final PlaceName place;

  @override
  Map<String, Object?> toJson() => {'source': 'SAVED', ...super.toJson(), 'place': place.toJson()};
}

/// "Use Bengaluru centre" (LOC-01.3), chosen rather than fallen back to: no banner.
class CentreChoice extends Choice {
  CentreChoice({required super.chosenAt})
    : super(point: GeoPoint.rounded(bengaluruCentre.lat, bengaluruCentre.lon), localityId: null);

  @override
  Map<String, Object?> toJson() => {'source': 'CENTRE', ...super.toJson()};
}

/// LOC-02 for guests: kept on this phone only; synced places are ST-072.
class SavedPlace {
  const SavedPlace({
    required this.id,
    required this.name,
    required this.point,
    required this.localityId,
    required this.localityName,
  });

  final String id;
  final PlaceName name;
  final GeoPoint point;
  final String? localityId;

  /// The locality it was saved from, shown under its name (API-30.1 `localityName`).
  final String? localityName;

  static SavedPlace? tryParse(Object? json) {
    if (json is! Map<String, dynamic>) return null;
    final name = PlaceName.tryParse(json);
    final point = GeoPoint.tryParse(json['point']);
    final (id, localityId, localityName) = (json['id'], json['localityId'], json['localityName']);
    if (id is! String || name == null || point == null) return null;
    if (localityId is! String? || localityName is! String?) return null;
    return SavedPlace(
      id: id,
      name: name,
      point: point,
      localityId: localityId,
      localityName: localityName,
    );
  }

  Map<String, Object?> toJson() => {
    'id': id,
    ...name.toJson(),
    'point': point.toJson(),
    'localityId': localityId,
    'localityName': localityName,
  };
}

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

enum SavePlaceProblem { nameRequired, nameTaken, tooMany }

/// LOC-02.1 for a new place: an Other place needs a name no other place has, and Home or Work
/// replaces the one already saved, so only a new place counts against the limit.
SavePlaceProblem? savePlaceProblem(
  List<SavedPlace> places,
  SavedLocationLabel label,
  String customName,
) {
  final folded = customName.trim().toLowerCase();
  if (label == SavedLocationLabel.other) {
    if (folded.isEmpty) return SavePlaceProblem.nameRequired;
    if (places.any((place) => place.name.customName?.toLowerCase() == folded)) {
      return SavePlaceProblem.nameTaken;
    }
  }
  final isReplacing =
      label != SavedLocationLabel.other && places.any((place) => place.name.label == label);
  return !isReplacing && places.length >= maxSavedPlaces ? SavePlaceProblem.tooMany : null;
}

/// The places after saving [place]: Home or Work replaces the one saved before.
List<SavedPlace> withPlace(List<SavedPlace> places, SavedPlace place) => [
  for (final saved in places)
    if (place.name.label == SavedLocationLabel.other || saved.name.label != place.name.label) saved,
  place,
];
