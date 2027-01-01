import 'dart:async';

import 'package:cupertino_ui/cupertino_ui.dart' show GlobalCupertinoLocalizations;
import 'package:flutter_localizations/flutter_localizations.dart' show GlobalWidgetsLocalizations;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/look/brand_bar.dart';
import 'package:itsnearby/core/session.dart';
import 'package:itsnearby/features/customer/profile/branch_profile_screen.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/branch_profile.dart';
import '../../support/identity_api.dart';
import '../../support/test_app.dart';
import '../../support/url_launcher.dart';

const _path = '/v1/branches/$branchId';

/// SCR-MC-07 on Android (design ST-043 §3, UX review §10): the profile's states, header, banners,
/// open now and live status, location and hours, in English and Kannada.
void main() {
  late DateTime now;
  late FakeIdentityApi api;

  /// Opens the profile from a screen under it, answering the profile read with [answer].
  Future<void> openProfile(
    WidgetTester tester, {
    FutureOr<Object?> Function()? answer,
    Locale locale = const Locale('en'),
  }) async {
    now = DateTime.utc(2026, 12, 15, 10);
    api = FakeIdentityApi(() => now);
    api.answers[_path] = (_) => answer == null ? branchAnswer() : answer();
    final container = testContainer(api.adapter, clock: () => now);
    addTearDown(container.dispose);
    await tester.pumpWidget(
      UncontrolledProviderScope(
        container: container,
        child: MaterialApp(
          locale: locale,
          supportedLocales: AppLocalizations.supportedLocales,
          localizationsDelegates: const [
            AppLocalizations.delegate,
            GlobalMaterialLocalizations.delegate,
            GlobalCupertinoLocalizations.delegate,
            GlobalWidgetsLocalizations.delegate,
          ],
          home: Builder(
            builder: (context) => TextButton(
              onPressed: () => Navigator.of(context).push(
                MaterialPageRoute<void>(
                  builder: (_) => const BranchProfileScreen(branchId: branchId),
                ),
              ),
              child: const Text('Results'),
            ),
          ),
        ),
      ),
    );
    await tester.tap(find.text('Results'));
    await tester.pumpAndSettle();
  }

  Future<void> openWith(WidgetTester tester, Map<String, Object?> changes) =>
      openProfile(tester, answer: () => branchAnswer(changes: changes));

  /// intl's narrow no-break space before AM and PM, as a pattern-friendly space.
  Finder textContaining(String text) => find.byWidgetPredicate(
    (widget) => widget is Text && (widget.data ?? '').replaceAll(' ', ' ').contains(text),
  );

  testWidgets('a storefront: header, open now, address, description and the week', (tester) async {
    await openProfile(tester);

    expect(find.text('Sri Ganesh Electricals'), findsOneWidget);
    expect(find.text('Electricians · Electrical shops'), findsOneWidget);
    expect(find.text('Verified business'), findsOneWidget);
    expect(textContaining('Open now · Closes 6:00 PM'), findsOneWidget);
    expect(find.text('80 Feet Road, Koramangala'), findsOneWidget);
    expect(find.text('Wiring, fans and repairs since 1998.'), findsOneWidget);
    expect(find.text('Opening hours'), findsOneWidget);
    expect(find.text('Monday'), findsOneWidget);
    expect(textContaining('9:00 AM – 6:00 PM'), findsNWidgets(5));
    expect(find.text('Closed'), findsNWidgets(2));
    expect(find.text('Holidays and special hours'), findsNothing);
    expect(find.textContaining('Serves'), findsNothing);
  });

  testWidgets('BUG-101: says beside the mark what was checked, and leads to the whole of it', (
    tester,
  ) async {
    final opened = mockUrlLauncher();
    await openProfile(tester);

    expect(
      find.text('We checked who runs it, not its trade licences or the quality of its work.'),
      findsOneWidget,
    );
    await tester.tap(find.widgetWithText(TextButton, 'What “Verified business” means'));
    await tester.pumpAndSettle();

    expect(opened, ['http://10.0.2.2:3000/en/legal/verified-business']);
  });

  testWidgets('the business is the title, its branch the line under it (DEC-084, BUG-053)', (
    tester,
  ) async {
    await openWith(tester, const {
      'businessName': 'Ganesh Group',
      'name': 'Jayanagar',
      'isVerifiedProvider': false,
    });

    expect(find.widgetWithText(PageTitle, 'Ganesh Group'), findsOneWidget);
    expect(find.text('Jayanagar'), findsOneWidget);
    expect(find.text('Verified business'), findsNothing);
  });

  testWidgets('in Kannada: Kannada names where given, English otherwise', (tester) async {
    await openProfile(tester, locale: const Locale('kn'));

    expect(find.text('ಶ್ರೀ ಗಣೇಶ್ ಎಲೆಕ್ಟ್ರಿಕಲ್ಸ್'), findsOneWidget);
    // One name in English, so it is said once, by the one that has it in Kannada (DEC-084).
    expect(find.text('Sri Ganesh Electricals'), findsNothing);
    expect(find.text('ಎಲೆಕ್ಟ್ರಿಷಿಯನ್ · Electrical shops'), findsOneWidget);
    expect(find.text('ಸೋಮವಾರ'), findsOneWidget);
  });

  testWidgets('a service area: the localities and the radius, never an address (LOC-05)', (
    tester,
  ) async {
    await openWith(tester, serviceAreaChanges);

    expect(find.text('Serves: Koramangala, HSR Layout'), findsOneWidget);
    expect(find.text('Up to about 6 km away'), findsOneWidget);
    expect(find.text('80 Feet Road, Koramangala'), findsNothing);
  });

  testWidgets('a PG that shows only its area is in it, and gives the address by phone (ST-114)', (
    tester,
  ) async {
    await openWith(tester, {...serviceAreaChanges, 'isStay': true});

    expect(find.text('In Koramangala. Call for the address.'), findsOneWidget);
    expect(find.textContaining('Serves'), findsNothing);
    expect(find.textContaining('Up to about'), findsNothing);
  });

  testWidgets('a PG that shows its address does, as any shop (ST-114)', (tester) async {
    await openWith(tester, const {'isStay': true});

    expect(find.text('80 Feet Road, Koramangala'), findsOneWidget);
    expect(find.textContaining('Call for the address'), findsNothing);
  });

  testWidgets('a PG on the map without its address in words is not one to call (ST-114)', (
    tester,
  ) async {
    await openWith(tester, const {
      'isStay': true,
      'publicLocation': {'lat': 12.935, 'lon': 77.624, 'addressText': null},
    });

    expect(find.textContaining('Call for the address'), findsNothing);
  });

  testWidgets('a hybrid: its address, then the area it also serves', (tester) async {
    await openWith(tester, {
      'locationType': 'HYBRID',
      'serviceArea': {
        'summary': 'HSR Layout',
        'localityNames': ['HSR Layout'],
      },
    });

    expect(find.text('80 Feet Road, Koramangala'), findsOneWidget);
    expect(find.text('Also serves: HSR Layout'), findsOneWidget);
    expect(find.textContaining('Up to about'), findsNothing);
  });

  testWidgets('a storefront the API gives no address shows no location block', (tester) async {
    await openWith(tester, const {
      'publicLocation': {'lat': 12.935, 'lon': 77.624, 'addressText': null},
    });

    expect(find.text('80 Feet Road, Koramangala'), findsNothing);
  });

  testWidgets('a service area with only a radius shows the radius', (tester) async {
    await openWith(tester, {
      ...serviceAreaChanges,
      'serviceArea': {'summary': '', 'localityNames': <String>[], 'approxRadiusKm': 3},
    });

    expect(find.text('Up to about 3 km away'), findsOneWidget);
    expect(find.textContaining('Serves'), findsNothing);
  });

  testWidgets('permanently closed says so, and why calls are off (DEC-034)', (tester) async {
    await openWith(tester, const {'operationalStatus': 'PERMANENTLY_CLOSED'});

    expect(find.text('Permanently closed'), findsOneWidget);
    expect(
      find.text('This business has closed, so calls and directions are turned off.'),
      findsOneWidget,
    );
  });

  testWidgets('temporarily closed says so', (tester) async {
    await openWith(tester, const {'operationalStatus': 'TEMPORARILY_CLOSED'});

    expect(find.text('Temporarily closed'), findsOneWidget);
    expect(find.text('Permanently closed'), findsNothing);
  });

  group('live status (01 §4.7, PROV-06.1)', () {
    Map<String, Object?> live(String status, {bool isCurrent = true, String expiresAt = ''}) => {
      'liveStatus': {
        'status': status,
        'isCurrent': isCurrent,
        'setAt': '2026-12-15T09:00:00Z',
        'expiresAt': expiresAt.isEmpty ? '2026-12-15T11:00:00Z' : expiresAt,
      },
    };

    for (final (status, text) in [
      ('AVAILABLE', 'Available now · Updated 1 hour ago'),
      ('BUSY', 'Busy right now · Updated 1 hour ago'),
      ('UNAVAILABLE', 'Not available right now · Updated 1 hour ago'),
    ]) {
      testWidgets('$status while current: "$text"', (tester) async {
        await openWith(tester, live(status));

        expect(find.text(text), findsOneWidget);
      });
    }

    testWidgets('one the API no longer calls current is not recently confirmed', (tester) async {
      await openWith(tester, live('AVAILABLE', isCurrent: false));

      expect(find.text('Not recently confirmed'), findsOneWidget);
      expect(find.text('Available now'), findsNothing);
    });

    testWidgets('one past its expiry on the phone is not recently confirmed', (tester) async {
      await openWith(tester, live('AVAILABLE', expiresAt: '2026-12-15T10:00:00Z'));

      expect(find.text('Not recently confirmed'), findsOneWidget);
      expect(find.text('Available now'), findsNothing);
    });

    testWidgets('an unmanaged listing: the notice and no live status (V2-LIF-03.1)', (
      tester,
    ) async {
      await openWith(tester, {...live('AVAILABLE'), 'managementStatus': 'UNMANAGED'});

      expect(
        find.text("This business isn't currently managed on PeekNear. Details may be out of date."),
        findsOneWidget,
      );
      expect(find.text('Available now'), findsNothing);
      expect(find.text('Not recently confirmed'), findsNothing);
    });
  });

  testWidgets('hours not provided, and the coming special days with their notes', (tester) async {
    await openWith(tester, {
      'hours': {
        'regular': <Object>[],
        'special': [
          {
            'dateFrom': '2026-12-25',
            'dateTo': '2026-12-25',
            'kind': 'EMERGENCY_ONLY',
            'note': 'Call ahead',
          },
          {'dateFrom': '2026-12-31', 'dateTo': '2027-01-01', 'kind': 'CLOSED'},
        ],
        'openNow': null,
        'nextChange': null,
      },
    });

    expect(find.text('Hours not provided'), findsNWidgets(2));
    expect(find.text('Holidays and special hours'), findsOneWidget);
    expect(find.text('25 Dec'), findsOneWidget);
    expect(find.text('Emergencies only · Call ahead'), findsOneWidget);
    expect(find.text('31 Dec – 1 Jan'), findsOneWidget);
    expect(find.text('Closed'), findsOneWidget);
  });

  testWidgets('loading shows the skeleton, read out once', (tester) async {
    final held = Completer<Object?>();
    await openProfile(tester, answer: () => held.future);

    expect(find.bySemanticsLabel('Loading…'), findsOneWidget);
    expect(find.text('Sri Ganesh Electricals'), findsNothing);

    held.complete(branchAnswer());
    await tester.pumpAndSettle();
    expect(find.text('Sri Ganesh Electricals'), findsOneWidget);
  });

  testWidgets("after a sign-out the last user's answer is never shown while reading again (S-1)", (
    tester,
  ) async {
    final guestAnswer = Completer<Object?>();
    await openProfile(
      tester,
      answer: () => api.requests.last.headers['Authorization'] == null
          ? guestAnswer.future
          : branchAnswer(changes: {...signedInChanges, 'name': 'Signed-in view'}),
    );
    final container = ProviderScope.containerOf(tester.element(find.byType(BranchProfileScreen)));
    final session = container.read(sessionProvider.notifier);
    unawaited(session.signInWithCode('challenge-1', '123456'));
    await tester.pumpAndSettle();
    expect(find.text('Signed-in view'), findsOneWidget);

    unawaited(session.signOut());
    await tester.pumpAndSettle();

    expect(find.text('Signed-in view'), findsNothing);
    expect(find.bySemanticsLabel('Loading…'), findsOneWidget);
    guestAnswer.complete(branchAnswer());
    await tester.pumpAndSettle();
    expect(find.text('Sri Ganesh Electricals'), findsOneWidget);
  });

  testWidgets('a branch that is not public: no longer available, and Back leaves', (tester) async {
    await openProfile(tester, answer: () => problem(404, 'not_found'));

    expect(find.text('This listing is no longer available'), findsOneWidget);

    await tester.tap(find.text('Back'));
    await tester.pumpAndSettle();
    expect(find.text('Results'), findsOneWidget);
  });

  testWidgets('a failed read says so, and Try again reads again', (tester) async {
    var isFailing = true;
    await openProfile(
      tester,
      answer: () => isFailing ? problem(503, 'dependency_unavailable') : branchAnswer(),
    );

    expect(find.text("We couldn't load this business. Try again shortly."), findsOneWidget);

    isFailing = false;
    await tester.tap(find.text('Try again'));
    await tester.pumpAndSettle();
    expect(find.text('Sri Ganesh Electricals'), findsOneWidget);
    expect(api.requestsTo(_path), hasLength(2));
  });

  group('open now comes back with the app (design §3)', () {
    Future<void> leaveAndComeBack(WidgetTester tester) async {
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.inactive);
      tester.binding.handleAppLifecycleStateChanged(AppLifecycleState.resumed);
      await tester.pumpAndSettle();
    }

    testWidgets('past the next change it reads again, once per return', (tester) async {
      await openProfile(tester);
      now = DateTime.utc(2026, 12, 15, 12, 30);

      await leaveAndComeBack(tester);

      expect(api.requestsTo(_path), hasLength(2));
    });

    testWidgets('within half an hour, before the next change or with none, it reads nothing', (
      tester,
    ) async {
      for (final nextChangeAt in ['2026-12-15T12:30:00Z', null]) {
        await tester.pumpWidget(const SizedBox());
        await openWith(tester, {'hours': weekdayHours(nextChangeAt: nextChangeAt)});
        now = DateTime.utc(2026, 12, 15, 10, 29);

        await leaveAndComeBack(tester);

        expect(api.requestsTo(_path), hasLength(1));
      }
    });

    testWidgets('after half an hour it reads again, as it shows prices and stock (INV-06)', (
      tester,
    ) async {
      await openWith(tester, {'hours': weekdayHours(nextChangeAt: null)});
      now = DateTime.utc(2026, 12, 15, 10, 30);

      await leaveAndComeBack(tester);

      expect(api.requestsTo(_path), hasLength(2));
    });
  });

  testWidgets('at 200 % text in Kannada nothing overflows (NFR-11)', (tester) async {
    tester.platformDispatcher.textScaleFactorTestValue = 2;
    addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);

    await openWith(tester, {'operationalStatus': 'TEMPORARILY_CLOSED', ...serviceAreaChanges});
    await tester.pumpWidget(const SizedBox.shrink());
    await openProfile(
      tester,
      locale: const Locale('kn'),
      answer: () => branchAnswer(changes: {'managementStatus': 'UNMANAGED', ...serviceAreaChanges}),
    );

    expect(tester.takeException(), isNull);
  });
}
