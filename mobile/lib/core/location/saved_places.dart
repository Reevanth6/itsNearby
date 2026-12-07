import 'location.dart';

// LOC-02 for guests (ST-024): places kept on this phone and the rules for saving one.

/// LOC-02.1 (provisional): saved places per user, Home and Work included.
const maxSavedPlaces = 10;

/// LOC-02.1 (owner, DEC-015): an Other place's name is 1–40 characters, counted in UTF-16 code
/// units like the web, after trimming. Checked when saving, never when reading
/// (stored_location.dart).
const maxPlaceNameLength = 40;

/// LOC-02 for guests: kept on this phone only; synced places are ST-072.
class SavedPlace {
  const SavedPlace({
    required this.id,
    required this.name,
    required this.point,
    required this.localityId,
    required this.localityName,
  });

  /// The chosen [origin] saved as [name] (LOC-02.1); a locality's name is kept as its area.
  SavedPlace.from(Choice origin, {required this.id, required this.name})
    : point = origin.point,
      localityId = origin.localityId,
      localityName = origin is LocalityChoice ? origin.label : null;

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

  /// This place as the origin, chosen at [chosenAt]; the other places stay as they are (AC-LOC-02).
  SavedChoice toChoice({required DateTime chosenAt}) =>
      SavedChoice(point: point, localityId: localityId, chosenAt: chosenAt, place: name);

  Map<String, Object?> toJson() => {
    'id': id,
    ...name.toJson(),
    'point': point.toJson(),
    'localityId': localityId,
    'localityName': localityName,
  };
}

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
