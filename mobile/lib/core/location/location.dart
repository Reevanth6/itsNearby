import 'dart:math';

// Where searches start from (LOC-01, ST-024): points, localities, place names and the origins a
// user chooses. What the user chooses stays on this phone (LOC-01.8, LOC-02 for guests, ARC-07.2)
// and leaves it only as a search origin. Saved places: saved_places.dart; what is kept and the
// origin precedence: stored_location.dart.

/// SCR-MC-02 (LOC-01.4): a fix less accurate than this is shown as "Approximate location".
const approximateFixMetres = 1000.0;

// 3 decimal places is about 100 m: enough for a search origin, too coarse to pinpoint a home.
const _keptDecimalPlaces = 3;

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

/// The suburb or town nearest to a fix outside Bengaluru, and about how far it is (ST-119).
class ServedArea {
  const ServedArea({required this.locality, required this.distanceKm});

  final Locality locality;
  final int distanceKm;

  /// As the API answers it and the phone keeps it; null when it doesn't fit.
  static ServedArea? tryParse(Object? json) {
    if (json case {
      'locality': {
        'id': final String id,
        'name': final String name,
        'centroid': final Object? centroid,
      },
      'distanceKm': final int distanceKm,
    }) {
      final point = GeoPoint.tryParse(centroid);
      if (point == null) return null;
      return ServedArea(
        locality: Locality(id: id, name: name, centroid: point),
        distanceKm: distanceKm,
      );
    }
    return null;
  }

  Map<String, Object?> toJson() => {
    'locality': {'id': locality.id, 'name': locality.name, 'centroid': locality.centroid.toJson()},
    'distanceKm': distanceKm,
  };
}

/// LOC-02.1 `label` (API-30.1, `engagement.saved_locations.label`).
enum SavedLocationLabel { home, work, other }

/// LOC-02.1: Home and Work are named by their label; an Other place needs a [customName]. The API
/// names (API-30.1) are kept, so ST-072 can send these places to `POST /v1/me/sync` as they are.
class PlaceName {
  const PlaceName.home() : label = SavedLocationLabel.home, customName = null;

  const PlaceName.work() : label = SavedLocationLabel.work, customName = null;

  const PlaceName.other(String this.customName) : label = SavedLocationLabel.other;

  /// What the save form gives: Home or Work ignore [typedName]; an Other place takes it trimmed.
  factory PlaceName.of(SavedLocationLabel label, String typedName) => switch (label) {
    SavedLocationLabel.home => const PlaceName.home(),
    SavedLocationLabel.work => const PlaceName.work(),
    SavedLocationLabel.other => PlaceName.other(typedName.trim()),
  };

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
    final shared = _sharedFieldsOf(json);
    if (shared == null) return null;
    final (:point, :localityId, :chosenAt) = shared;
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
          nearestServedArea: ServedArea.tryParse(json['nearestServedArea']),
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
      // Anything else, a Bengaluru centre kept before DEC-016 removed it among them.
      _ => null,
    };
  }

  /// The fields every source has, or null when one doesn't fit.
  static ({GeoPoint point, String? localityId, DateTime chosenAt})? _sharedFieldsOf(
    Map<String, dynamic> json,
  ) {
    final point = GeoPoint.tryParse(json['point']);
    final localityId = json['localityId'];
    final chosenAt = switch (json['chosenAt']) {
      final String text => DateTime.tryParse(text),
      _ => null,
    };
    if (point == null || localityId is! String? || chosenAt == null) return null;
    return (point: point, localityId: localityId, chosenAt: chosenAt);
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
    this.nearestServedArea,
  });

  /// The fix was less accurate than 1 km.
  final bool isApproximate;

  /// False outside Bengaluru (LOC-01.6), where searching is still allowed; null when reverse
  /// geocoding failed, so it is neither called outside nor saved (LOC-02.1).
  final bool? isInServiceRegion;

  /// Outside Bengaluru, the nearest area that is served, when one is near enough (ST-119).
  final ServedArea? nearestServedArea;

  @override
  Map<String, Object?> toJson() => {
    'source': 'CURRENT',
    ...super.toJson(),
    'isApproximate': isApproximate,
    'isInServiceRegion': isInServiceRegion,
    'nearestServedArea': nearestServedArea?.toJson(),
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

  final PlaceName place;

  @override
  Map<String, Object?> toJson() => {'source': 'SAVED', ...super.toJson(), 'place': place.toJson()};
}

/// LOC-01.7 (owner, DEC-016): the suburb or town nearest the phone's IP location, used while the
/// user has chosen nothing. Never kept.
class ApproximateArea {
  const ApproximateArea({required this.locality, required this.attribution});

  final Locality locality;

  /// The IP database's credit, which its licence asks for wherever the area shows; null when the
  /// API gives none (its development fake).
  final String? attribution;
}
