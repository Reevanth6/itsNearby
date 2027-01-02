import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/account/legal_link.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import '../../support/url_launcher.dart';
import '../provider/today_test_support.dart';

/// Settings → Legal (ST-080 slice 4; LEG-01, LEG-04, DEC-047 Q9): the versions in force, the
/// Grievance Officer, and raising or checking a grievance in the browser.
const _policies = {
  'policies': [
    {'type': 'TERMS', 'version': '1.0', 'effectiveDate': '2026-12-01'},
    {'type': 'PRIVACY', 'version': '1.1', 'effectiveDate': null},
  ],
  'grievanceOfficer': {
    'name': 'Asha Rao',
    'email': 'grievance@example.in',
    'postalAddress': '2 Test Road',
  },
  'operator': {
    'legalName': 'Example Services Private Limited',
    'registeredOffice': '1 Test Road',
    'companyNumber': 'U00000KA2027PTC000000',
    'customerCareEmail': 'care@example.in',
    'customerCarePhone': '080 0000 0000',
  },
};

FakeHttpAdapter _api(FutureOr<Object?> Function() policies) => FakeHttpAdapter(
  respond: (request) => request.path == '/v1/legal/policies' ? policies() : const {'items': []},
);

Future<void> _openLegal(
  WidgetTester tester,
  FakeHttpAdapter api, {
  Locale locale = const Locale('en'),
  bool isStillLoading = false,
}) async {
  final container = testContainer(api);
  addTearDown(container.dispose);
  await pumpApp(tester, container, locale: locale);
  // At the foot of the home, in words (ST-097).
  await tester.scrollUntilVisible(find.byType(LegalLink), 200);
  await tester.tap(find.byType(LegalLink));
  // A spinner never settles: then the route's transition is pumped through instead.
  if (isStillLoading) {
    await tester.pump();
    await tester.pump(const Duration(seconds: 1));
  } else {
    await tester.pumpAndSettle();
  }
}

void main() {
  testWidgets('shows each policy in force and the Grievance Officer', (tester) async {
    await _openLegal(tester, _api(() => _policies));

    expect(find.widgetWithText(AppBar, 'Legal'), findsOneWidget);
    expect(find.text('Version 1.0, in force since Dec 1, 2026'), findsOneWidget);
    expect(find.text('Version 1.1'), findsOneWidget);
    expect(find.text('Asha Rao\ngrievance@example.in\n2 Test Road'), findsOneWidget);
    // BUG-098: who runs the service, where they are and how to reach them.
    expect(
      find.text(
        'Example Services Private Limited\n1 Test Road\n'
        'Company number (CIN): U00000KA2027PTC000000\ncare@example.in · 080 0000 0000',
        skipOffstage: false,
      ),
      findsOneWidget,
    );
  });

  testWidgets('BUG-098: an older API gives the officer alone, and About still opens', (
    tester,
  ) async {
    final opened = mockUrlLauncher();
    await _openLegal(
      tester,
      _api(
        () => const {
          'policies': <Object>[],
          'grievanceOfficer': {'name': 'Asha Rao', 'email': 'grievance@example.in'},
        },
      ),
    );

    expect(find.text('Asha Rao\ngrievance@example.in'), findsOneWidget);
    await tester.tap(find.widgetWithText(ListTile, 'About and contact'));
    await tester.pumpAndSettle();
    expect(opened, ['http://10.0.2.2:3000/en/legal/about']);
  });

  testWidgets('opens every legal and grievance page in the browser', (tester) async {
    final opened = mockUrlLauncher();
    // As high as the whole list.
    tester.view.physicalSize = const Size(400, 1600);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    await _openLegal(tester, _api(() => _policies));

    for (final finder in find.byType(ListTile).evaluate().toList()) {
      await tester.tap(find.byWidget(finder.widget));
      await tester.pumpAndSettle();
    }

    expect(opened, [
      'http://10.0.2.2:3000/en/legal/terms',
      'http://10.0.2.2:3000/en/legal/privacy',
      'http://10.0.2.2:3000/en/legal/grievance-officer',
      'http://10.0.2.2:3000/en/grievance',
      'http://10.0.2.2:3000/en/grievance#check-title',
      'http://10.0.2.2:3000/en/legal/about',
      'http://10.0.2.2:3000/en/legal/how-results-are-ordered',
    ]);
  });

  testWidgets('keeps the links while the versions load or fail, and tries again', (tester) async {
    final gate = Completer<Object?>();
    var answers = 0;
    await _openLegal(
      tester,
      _api(() {
        answers += 1;
        return answers == 1 ? gate.future : _policies;
      }),
      isStillLoading: true,
    );
    expect(find.byType(CircularProgressIndicator), findsOneWidget);
    expect(find.text('Raise a grievance'), findsOneWidget);

    gate.complete('not the policies');
    await tester.pumpAndSettle();
    expect(find.text("The versions can't be shown right now."), findsOneWidget);
    expect(find.text('Check a ticket'), findsOneWidget);

    await tester.tap(find.widgetWithText(TextButton, 'Try again'));
    await tester.pumpAndSettle();
    expect(find.text('Version 1.1'), findsOneWidget);
  });

  testWidgets('pulling down reads the versions again', (tester) async {
    var answers = 0;
    await _openLegal(
      tester,
      _api(() {
        answers += 1;
        return _policies;
      }),
    );

    await tester.fling(find.text('Raise a grievance'), const Offset(0, 400), 1000);
    await tester.pumpAndSettle();
    expect(answers, 2);
  });

  testWidgets('an empty answer is an error, not an empty screen', (tester) async {
    await _openLegal(tester, _api(() => const FakeResponse(204)));

    expect(find.text("The versions can't be shown right now."), findsOneWidget);
  });

  testWidgets('the home names the way in words, 48 dp tall, and has no shield (UX-54, NFR-11.1)', (
    tester,
  ) async {
    final container = testContainer(_api(() => _policies));
    addTearDown(container.dispose);
    await pumpApp(tester, container);
    final link = find.widgetWithText(TextButton, 'Terms, privacy and grievances');
    await tester.scrollUntilVisible(link, 200);

    expect(tester.getSize(link).height, greaterThanOrEqualTo(48));
    expect(find.byIcon(Icons.policy_outlined), findsNothing);
  });

  testWidgets('business mode has it in the account sheet', (tester) async {
    await openToday(tester, answers: {'/v1/legal/policies': (_) => _policies});

    await tester.tap(find.byTooltip('Account'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Terms, privacy and grievances'));
    await tester.pumpAndSettle();
    expect(find.widgetWithText(AppBar, 'Legal'), findsOneWidget);
  });
}
