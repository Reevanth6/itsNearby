import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_client.dart';
import 'package:itsnearby/core/app_mode.dart';
import 'package:itsnearby/core/look/brand_bar.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/test_app.dart';
import '../../support/url_launcher.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// SCR-MP-01's states: no business, a failed or offline read, failed branches and durations.

void main() {
  group('states', () {
    testWidgets('no business any more: create on the web, or back to customer mode', (
      tester,
    ) async {
      final opened = mockUrlLauncher();
      final (api: _, :container) = await openToday(
        tester,
        answers: {
          businessesPath: (_) => {'items': <Object>[]},
        },
      );

      expect(find.text("You don't run a business on PeekNear yet."), findsOneWidget);
      expect(find.widgetWithText(PageTitle, 'Today'), findsOneWidget);
      await tester.tap(find.text('Create or claim your business'));
      await tester.pumpAndSettle();
      expect(opened, ['$webBaseUrl/provider/onboarding']);

      await tester.tap(find.text('Back to customer mode'));
      await tester.pumpAndSettle();
      expect(container.read(appModeProvider), AppMode.customer);
    });

    testWidgets('a failed read says so, and Try again reads again', (tester) async {
      var isFailing = true;
      await openToday(
        tester,
        answers: {
          businessesPath: (_) => isFailing
              ? const FakeResponse(500, {'code': 'internal'})
              : {
                  'items': [businessJson()],
                },
        },
      );

      expect(find.text("We couldn't load this. Try again."), findsOneWidget);
      isFailing = false;
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      expect(statusHeading(noStatusSet), findsOneWidget);
    });

    testWidgets('offline with nothing loaded says so', (tester) async {
      await openToday(
        tester,
        answers: {
          businessesPath: (request) =>
              throw DioException.connectionError(requestOptions: request, reason: 'offline'),
        },
      );

      expect(
        find.text("You're offline. Connect to the internet to see your business."),
        findsOneWidget,
      );
    });

    testWidgets('a failed branch read says so; Try again reads again', (tester) async {
      var answer = const FakeResponse(500, {'code': 'internal'});
      final (:api, container: _) = await openToday(
        tester,
        answers: {branchesPath(): (_) => answer},
      );

      expect(find.text("We couldn't load this. Try again."), findsOneWidget);
      answer = const FakeResponse(404, {'code': 'not_found'});
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      expect(
        find.text("We can't find this branch, or you don't have access to it any more."),
        findsOneWidget,
      );
      expect(api.requestsTo('/v1/auth/token/refresh'), hasLength(2), reason: 'the roles re-read');
    });

    testWidgets('failed duration options say so; Try again reads them again', (tester) async {
      var isFailing = true;
      await openToday(
        tester,
        answers: {
          optionsPath: (_) =>
              isFailing ? const FakeResponse(500, {'code': 'internal'}) : optionsJson,
        },
      );

      expect(find.text("We couldn't load this. Try again."), findsOneWidget);
      final busy = tester.widget<OutlinedButton>(find.widgetWithText(OutlinedButton, 'Busy'));
      expect(busy.onPressed, isNull, reason: 'no duration to set it for');
      isFailing = false;
      await tester.tap(find.text('Try again'));
      await tester.pumpAndSettle();
      expect(find.text('A new status lasts 4 hours.'), findsOneWidget);
    });
  });
}
