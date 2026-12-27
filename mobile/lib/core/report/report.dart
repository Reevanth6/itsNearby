import '../profile/public_branch.dart';
import '../search/search_values.dart';

// "Report wrong info" (ST-071 design §1, §2; DEC-093): what can be wrong with a shop, and who
// hears of it. The same rules as the web's report.ts.

/// The API's reasons (API-70.7) that a shop's or an item's page offers, or that its owner is asked
/// about.
enum ReportReason with ApiNamed {
  wrongPhone('WRONG_PHONE'),
  wrongLocation('WRONG_LOCATION'),
  wrongCoverage('WRONG_COVERAGE'),
  wrongHours('WRONG_HOURS'),
  permanentlyClosed('PERMANENTLY_CLOSED'),
  wrongPrice('WRONG_PRICE'),
  wrongStock('WRONG_STOCK'),
  suspicious('SUSPICIOUS_BEHAVIOR'),
  other('OTHER');

  const ReportReason(this.apiName);

  @override
  final String apiName;

  /// Staff alone read these, and can't judge one without words (02 SCR-MC-11).
  bool get isStaffOnly => this == suspicious || this == other;
}

/// The API's limits on the words, in UTF-16 code units (`ReportValidation`).
const minReportDetails = 10;
const maxReportDetails = 500;

/// What can be wrong with [branch]'s page: where it is, or where it goes, by its kind.
List<ReportReason> shopReasonsOf(PublicBranch branch) => [
  ReportReason.wrongPhone,
  if (branch.locationType != LocationType.serviceAreaOnly) ReportReason.wrongLocation,
  if (branch.locationType != LocationType.storefront) ReportReason.wrongCoverage,
  ReportReason.wrongHours,
  if (!_isClosedForGood(branch)) ReportReason.permanentlyClosed,
  ReportReason.suspicious,
  ReportReason.other,
];

/// What can be wrong with one of its items (ST-071 design §1).
const offerReasons = [
  ReportReason.wrongPrice,
  ReportReason.wrongStock,
  ReportReason.suspicious,
  ReportReason.other,
];

/// Someone at the shop can put it right: it is managed, and not closed for good (§2).
bool canShopAnswer(PublicBranch branch) => !branch.isUnmanaged && !_isClosedForGood(branch);

bool _isClosedForGood(PublicBranch branch) =>
    branch.operationalStatus == OperationalStatus.permanentlyClosed;
