import '../../../core/location/location.dart';
import '../../../core/location/stored_location.dart';
import '../../../l10n/generated/app_localizations.dart';

/// LOC-01.9: under a search box, beside "Change area" (ST-097), it always says where searches start
/// from. Null while nothing is chosen: there is no default (owner, DEC-016), so the button asks for
/// an area.
String? areaText(AppLocalizations strings, Origin origin) => switch (origin) {
  ApproximateOrigin(:final area) => strings.locationApproximate(area.locality.name),
  NoOrigin() => null,
  ChosenOrigin(:final choice, :final isLastUsed) => switch (_nearText(strings, choice)) {
    final near when isLastUsed => strings.locationLastUsed(near),
    final near => near,
  },
};

/// "Near Home" and "Near Current location" would read wrong, so only an area is "near".
String _nearText(AppLocalizations strings, Choice choice) => switch (choice) {
  LocalityChoice(:final label) => strings.locationNear(label),
  _ => choiceName(strings, choice),
};

String choiceName(AppLocalizations strings, Choice choice) => switch (choice) {
  // SCR-MC-02 (LOC-01.4): a fix less accurate than 1 km says so.
  CurrentChoice(isApproximate: true) => strings.locationApproximateFix,
  CurrentChoice() => strings.locationCurrent,
  LocalityChoice(:final label) => label,
  SavedChoice(:final place) => placeName(strings, place),
};

String placeName(AppLocalizations strings, PlaceName place) => switch (place.label) {
  SavedLocationLabel.home => strings.locationHome,
  SavedLocationLabel.work => strings.locationWork,
  SavedLocationLabel.other => place.customName!,
};
