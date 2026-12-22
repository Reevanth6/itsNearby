import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'claim_test_support.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// A rejected claim and its appeal, as ST-093's tests open them.

const appealReason = 'My GST certificate shows this name.';

Map<String, Object?> before(String id) =>
    evidenceJson(id: id, status: 'REJECTED', createdAt: '2026-12-18T04:10:00Z');
Map<String, Object?> after(String id) =>
    evidenceJson(id: id, evidenceType: 'UTILITY_BILL', createdAt: '2026-12-20T05:00:00Z');

/// Decided on 19 December: a rejection, or a request for information.
Map<String, Object?> decided(
  List<Map<String, Object?>> evidence, {
  String status = 'REJECTED',
  bool isAppealable = true,
}) => claimDetailJson(
  status: status,
  isAppealable: isAppealable && status == 'REJECTED',
  appealBy: isAppealable ? '2027-01-18T04:30:00Z' : null,
  history: [
    {'status': 'SUBMITTED', 'at': '2026-12-18T04:30:00Z'},
    {'status': status, 'at': '2026-12-19T11:33:00Z'},
  ],
  evidence: evidence,
);

/// The claim screen's button, and the one that sends.
final writeAppeal = find.widgetWithText(FilledButton, 'Write your appeal');
final sendAppeal = find.widgetWithText(FilledButton, 'Send appeal');

bool isOn(WidgetTester tester, Finder button) =>
    tester.widget<FilledButton>(button).onPressed != null;

Future<void> showAppealButton(WidgetTester tester) =>
    tester.scrollUntilVisible(writeAppeal, 200, scrollable: find.byType(Scrollable).first);

Future<void> openForm(WidgetTester tester) => tapAndSettle(tester, writeAppeal);

Future<void> send(WidgetTester tester) async {
  await tester.tap(sendAppeal);
  await tester.pumpAndSettle();
}

List<Object?> idsSent(TodayApp app) => [
  for (final request in app.api.requestsTo(appealsPath()))
    (request.data as Map<String, Object?>)['evidenceIds'],
];
