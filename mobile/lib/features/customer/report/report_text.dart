import '../../../core/profile/public_branch.dart';
import '../../../core/report/report.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../profile/profile_view.dart';

// The words of "Report wrong info" (ST-071), the same as the web's.

/// A shop's page offers no choice about an item, so those have no words here.
String reasonText(AppLocalizations strings, ReportReason reason, PublicBranch branch) =>
    switch (reason) {
      ReportReason.wrongPhone => strings.reportWrongPhone,
      ReportReason.wrongLocation => strings.reportWrongLocation,
      // A PG that shows only its area doesn't serve it: people live there (ST-114).
      ReportReason.wrongCoverage =>
        branch.isStay ? strings.reportWrongCoverageStay : strings.reportWrongCoverage,
      ReportReason.wrongHours => strings.reportWrongHours,
      ReportReason.permanentlyClosed => strings.reportPermanentlyClosed,
      ReportReason.suspicious => strings.reportSuspicious,
      _ => strings.reportOther,
    };

/// The label of the words that go with a choice.
String detailsLabel(AppLocalizations strings, ReportReason reason) => switch (reason) {
  ReportReason.suspicious || ReportReason.other => strings.reportDetailsNeeded,
  ReportReason.permanentlyClosed => strings.reportDetailsHelp,
  _ => strings.reportDetails,
};

/// "We asked the shop to check its phone number", or that staff look at it: what the API said,
/// but for a possible fraud, of which the shop is never told, whoever manages it.
({String what, String next}) thanksText(
  AppLocalizations strings,
  ReportReason reason, {
  required bool isShopAsked,
}) {
  final asked = switch (reason) {
    ReportReason.wrongPhone => strings.reportAskedPhone,
    ReportReason.wrongLocation => strings.reportAskedLocation,
    ReportReason.wrongCoverage => strings.reportAskedCoverage,
    ReportReason.wrongHours => strings.reportAskedHours,
    ReportReason.permanentlyClosed => strings.reportAskedClosed,
    _ => null,
  };
  return isShopAsked && asked != null
      ? (what: asked, next: strings.reportAskedNext)
      : (what: strings.reportStaff, next: strings.reportStaffNext);
}

/// Whose page it is, in one line: the business, then its branch when that has a name of its own.
String shopLine(PublicBranch branch, String localeName) {
  final names = namesOf(branch, localeName);
  return names.businessName == names.name ? names.name : '${names.businessName} – ${names.name}';
}
