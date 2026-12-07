import '../../../core/location/location.dart';
import '../../../core/location/stored_location.dart';
import '../../../l10n/generated/app_localizations.dart';

/// LOC-01.9: the chip always says where searches start from.
String originText(AppLocalizations strings, Origin origin) => switch (origin) {
  ApproximateOrigin(:final area) => strings.locationApproximateArea(area.locality.name),
  // Owner, DEC-016: no default origin; the chip asks for one.
  NoOrigin() => strings.locationNone,
  ChosenOrigin(:final choice, isLastUsed: true) => strings.locationLastUsed(
    choiceName(strings, choice),
  ),
  ChosenOrigin(:final choice) => choiceName(strings, choice),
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
