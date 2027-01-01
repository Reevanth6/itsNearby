import 'dart:async';

import 'package:dio/dio.dart' show RequestOptions;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart' show Override;
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/app_mode.dart';
import 'package:itsnearby/features/provider/status/status_buttons.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/identity_api.dart';
import '../../support/test_app.dart';
import 'provider_fixtures.dart';

/// 06:30 UTC is noon in Bengaluru.
final todayNow = DateTime.utc(2026, 12, 20, 6, 30);

const businessesPath = '/v1/provider/businesses';
const claimsPath = '/v1/provider/claims';
const optionsPath = '/v1/provider/live-status-options';

String branchesPath([String businessId = 'business-1']) =>
    '/v1/provider/businesses/$businessId/branches';

String liveStatusPath([String branchId = 'branch-1']) =>
    '/v1/provider/branches/$branchId/live-status';

String schedulePath([String branchId = 'branch-1']) => '/v1/provider/branches/$branchId/schedule';

typedef TodayApp = ({FakeIdentityApi api, ProviderContainer container});

/// Provider mode's Today for a signed-in owner of one verified business with one branch, unless
/// [answers] says otherwise.
Future<TodayApp> openToday(
  WidgetTester tester, {
  Map<String, FutureOr<Object?> Function(RequestOptions request)> answers = const {},
  Locale locale = const Locale('en'),
  DateTime Function()? clock,
  FakeLiveStatusQueueStorage? queueStorage,
  List<Override> overrides = const [],
}) async {
  final now = clock ?? () => todayNow;
  final api = FakeIdentityApi(now)..hasProviderAccess = true;
  api.answers.addAll({
    businessesPath: (_) => {
      'items': [businessJson()],
    },
    claimsPath: (_) => {'items': <Object>[]},
    optionsPath: (_) => optionsJson,
    branchesPath(): (_) => {
      'items': [branchJson()],
    },
    schedulePath(): (_) => scheduleJson(),
    ...answers,
  });
  final container = testContainer(
    api.adapter,
    store: FakeSessionStore(refreshToken: 'refresh-0'),
    liveStatusQueueStorage: queueStorage,
    clock: now,
    overrides: overrides,
  );
  addTearDown(container.dispose);
  await pumpApp(tester, container, locale: locale);
  container.read(appModeProvider.notifier).switchToProvider();
  await tester.pumpAndSettle();
  return (api: api, container: container);
}

const noStatusSet = 'No status set. Customers see only your hours.';

/// The live status card's heading, which is read as one line: until when what status holds.
Finder statusHeading(String line, {String branch = 'Indiranagar'}) =>
    find.bySemanticsLabel(clock('Status for $branch: $line'));

/// The tick on the button of [status], which only the current one has.
Finder tickOn(String status) => find.descendant(
  of: find.widgetWithText(OutlinedButton, status),
  matching: find.byIcon(Icons.check),
);

/// The tick on any status button.
Finder get anyTick =>
    find.descendant(of: find.byType(StatusButtonRow), matching: find.byIcon(Icons.check));

/// Scrolls Today, which builds its cards as they come into view, to [text].
Future<void> showOnToday(WidgetTester tester, String text) async {
  await tester.dragUntilVisible(
    find.text(text),
    find.byType(ListView).first,
    const Offset(0, -100),
  );
  await tester.pumpAndSettle();
}

/// [text] with intl's narrow no-break space before AM and PM.
String clock(String text) =>
    text.replaceAllMapped(RegExp(' ([AP]M)'), (match) => '\u202f${match[1]}');
