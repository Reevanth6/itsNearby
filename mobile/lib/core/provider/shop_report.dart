import '../report/report.dart';
import '../search/search_values.dart';

/// API-70.9: what customers say is wrong with a branch or an item of it, for its owner (ST-071
/// design §4). Never who said it or in which words, and never a possible fraud (RPT-01.2): the API
/// sends none of it.
class ShopReport {
  const ShopReport({
    required this.id,
    required this.branchId,
    required this.offer,
    required this.reason,
    required this.people,
    required this.lastReportedOn,
    required this.answerBy,
    required this.currentPhone,
    required this.version,
  });

  /// Null for a reason this app has no words for: staff still have it (CS-17).
  static ShopReport? of(Map<String, dynamic> json) {
    final reason = byApiName(ReportReason.values, json['reason']);
    if (reason == null || reason.isStaffOnly) return null;
    return ShopReport(
      id: json['id'] as String,
      branchId: json['branchId'] as String,
      offer: switch (json['offer']) {
        null => null,
        final Object offer => ReportedOffer.fromJson(offer as Map<String, dynamic>),
      },
      reason: reason,
      people: json['people'] as int,
      lastReportedOn: json['lastReportedOn'] as String,
      answerBy: DateTime.parse(json['answerBy'] as String),
      currentPhone: json['currentPhone'] as String?,
      version: json['version'] as int,
    );
  }

  final String id;
  final String branchId;

  /// The product or service it is about; null for the branch itself.
  final ReportedOffer? offer;
  final ReportReason reason;
  final int people;

  /// A day, "YYYY-MM-DD" in India: the hour would tell a small shop who it was.
  final String lastReportedOn;
  final DateTime answerBy;
  final String? currentPhone;
  final int version;
}

class ReportedOffer {
  const ReportedOffer({required this.id, required this.title});

  factory ReportedOffer.fromJson(Map<String, dynamic> json) =>
      ReportedOffer(id: json['id'] as String, title: json['title'] as String);

  final String id;

  /// As it was when it was reported.
  final String title;
}

/// The owner's two answers (API-70.10).
enum ShopAnswer with ApiNamed {
  fixed('FIXED'),
  right('RIGHT');

  const ShopAnswer(this.apiName);

  @override
  final String apiName;
}
