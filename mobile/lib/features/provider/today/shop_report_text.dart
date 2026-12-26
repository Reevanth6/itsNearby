import '../../../core/provider/shop_report.dart';
import '../../../core/provider/web_pages.dart';
import '../../../core/report/report.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../customer/profile/hours_text.dart' show dateText, inIndia;

// The words of what customers say is wrong, for the owner (ST-071), the same as the web's.

String reportSaidText(AppLocalizations strings, ShopReport report) => switch (report.reason) {
  ReportReason.wrongPhone => strings.mpReportSaidPhone(report.people),
  ReportReason.wrongLocation => strings.mpReportSaidLocation(report.people),
  ReportReason.wrongCoverage => strings.mpReportSaidCoverage(report.people),
  ReportReason.wrongHours => strings.mpReportSaidHours(report.people),
  ReportReason.permanentlyClosed => strings.mpReportSaidClosed(report.people),
  ReportReason.wrongPrice => strings.mpReportSaidPrice(report.people),
  _ => strings.mpReportSaidStock(report.people),
};

String reportFixText(AppLocalizations strings, ShopReport report) => switch (report.reason) {
  ReportReason.wrongPhone => strings.mpReportFixPhone,
  ReportReason.wrongLocation => strings.mpReportFixLocation,
  ReportReason.wrongCoverage => strings.mpReportFixCoverage,
  ReportReason.wrongHours => strings.mpReportFixHours,
  ReportReason.permanentlyClosed => strings.mpReportFixClosed,
  ReportReason.wrongPrice => strings.mpReportFixPrice,
  _ => strings.mpReportFixStock,
};

/// "It is right" would be read the wrong way round where a customer says that something isn't.
String reportRightText(AppLocalizations strings, ShopReport report) => switch (report.reason) {
  ReportReason.permanentlyClosed => strings.mpReportRightClosed,
  ReportReason.wrongStock => strings.mpReportRightStock,
  _ => strings.mpReportRight,
};

/// "Jayanagar · 2 people · Today": where, how many, and the last day that anyone said so.
String reportWhereText(
  AppLocalizations strings,
  ShopReport report,
  String branchName,
  DateTime now,
) {
  final offer = report.offer;
  final isToday = report.lastReportedOn == _dayOf(now);
  return strings.mpReportWhere(
    offer == null ? branchName : '${offer.title}, $branchName',
    report.people,
    isToday ? strings.mpReportToday : dateText(strings.localeName, report.lastReportedOn),
  );
}

/// By when to answer; after that, that staff have it too.
String reportDueText(AppLocalizations strings, ShopReport report, DateTime now) =>
    report.answerBy.isAfter(now)
    ? strings.mpReportBy(dateText(strings.localeName, _dayOf(report.answerBy)))
    : strings.mpReportLate;

/// "YYYY-MM-DD" in India.
String _dayOf(DateTime moment) => inIndia(moment).toIso8601String().substring(0, 10);

/// The web page where [report]'s thing is changed; null for the hours, which the app changes.
Uri? reportFixPage(String businessId, ShopReport report) {
  final offer = report.offer;
  if (offer != null) return ProviderWebPages.offer(businessId, report.branchId, offer.id);
  Uri branch(BranchSection section) =>
      ProviderWebPages.branch(businessId, report.branchId, section);
  return switch (report.reason) {
    ReportReason.wrongHours => null,
    ReportReason.permanentlyClosed => ProviderWebPages.businessStatus(businessId),
    ReportReason.wrongLocation => branch(BranchSection.location),
    ReportReason.wrongCoverage => branch(BranchSection.area),
    _ => branch(BranchSection.contacts),
  };
}
