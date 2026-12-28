import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/profile/public_branch.dart';
import 'package:itsnearby/features/customer/profile/profile_hours_section.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart';

/// BUG-039 (PROV-05, 01 §4.6): emergency service and service hours, each apart from the week's.
void main() {
  List<WeeklyHours> rows(String kind, List<int> days, String opensAt, String closesAt) => [
    for (final day in days)
      WeeklyHours(scheduleKind: kind, dayOfWeek: day, opensAt: opensAt, closesAt: closesAt),
  ];

  Future<void> show(WidgetTester tester, List<WeeklyHours> regular) => tester.pumpWidget(
    MaterialApp(
      localizationsDelegates: AppLocalizations.localizationsDelegates,
      supportedLocales: AppLocalizations.supportedLocales,
      home: Scaffold(
        body: SingleChildScrollView(
          child: ProfileHoursSection(
            hours: ProfileHours(
              regular: regular,
              special: const [],
              openNow: null,
              nextChange: null,
            ),
          ),
        ),
      ),
    ),
  );

  testWidgets('emergency service and service hours have lines of their own', (tester) async {
    await show(tester, [
      ...rows(openingSchedule, [1, 2, 3, 4, 5, 6], '09:00', '18:00'),
      ...rows(serviceSchedule, [1, 2, 3, 4, 5], '00:00', '24:00'),
      ...rows(serviceSchedule, [7], '10:00', '12:00'),
      ...rows(emergencySchedule, [1, 2, 3, 4, 5, 6, 7], '00:00', '24:00'),
    ]);

    expect(find.text('Service hours'), findsOneWidget);
    expect(find.text('Monday – Friday'), findsOneWidget);
    expect(find.text('Emergency service'), findsOneWidget);
    expect(find.text('Every day'), findsOneWidget);
    expect(find.text('Open 24 hours'), findsNWidgets(2));
    // Sunday once as a closed day of the week, and once with its service hours.
    expect(find.text('Sunday'), findsNWidgets(2));
  });

  testWidgets('service hours that are the week are said once', (tester) async {
    await show(tester, rows(serviceSchedule, [1], '10:00', '16:00'));

    expect(find.text('Monday'), findsOneWidget);
    expect(find.text('Service hours'), findsNothing);
    expect(find.text('Emergency service'), findsNothing);
  });
}
