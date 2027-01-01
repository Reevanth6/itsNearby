import 'dart:async';

import 'package:cupertino_ui/cupertino_ui.dart' show GlobalCupertinoLocalizations;
import 'package:flutter/services.dart';
import 'package:flutter_localizations/flutter_localizations.dart' show GlobalWidgetsLocalizations;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/profile/share_text.dart';
import 'package:itsnearby/core/session.dart';
import 'package:itsnearby/features/customer/profile/branch_profile_screen.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/branch_profile.dart';
import '../../support/identity_api.dart';
import '../../support/test_app.dart';

const _path = '/v1/branches/$branchId';
const _origin = 'https://example.test';
const _shareChannel = MethodChannel('dev.fluttercommunity.plus/share');
const _profileUrl = '$_origin/en/b/sri-ganesh-electricals-koramangala-$branchId';

/// Share on the profile (design ST-043 §5, DEC-044, UX review §10; security review S-2): in the app
/// bar when the build has an https web site, with a text that never holds a phone or an address.
void main() {
  late List<String> shared;
  late FakeIdentityApi api;

  Future<void> openProfile(
    WidgetTester tester, {
    String? origin = _origin,
    Map<String, Object?> changes = const {},
    bool isSignedIn = false,
    Locale locale = const Locale('en'),
    FutureOr<Object?> Function()? answer,
  }) async {
    final now = DateTime.utc(2026, 12, 15, 10);
    api = FakeIdentityApi(() => now)..missingConsents = const [];
    api.answers[_path] = (_) => answer?.call() ?? branchAnswer(changes: changes);
    final container = testContainer(
      api.adapter,
      clock: () => now,
      store: FakeSessionStore(refreshToken: isSignedIn ? 'stored' : null),
      overrides: [shareOriginProvider.overrideWithValue(origin)],
    );
    addTearDown(container.dispose);
    unawaited(container.read(sessionProvider.notifier).restore());
    shared = [];
    final messenger = tester.binding.defaultBinaryMessenger;
    messenger.setMockMethodCallHandler(_shareChannel, (call) async {
      shared.add((call.arguments as Map<Object?, Object?>)['text']! as String);
      return 'dev.fluttercommunity.plus/share/unavailable';
    });
    addTearDown(() => messenger.setMockMethodCallHandler(_shareChannel, null));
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
          home: const BranchProfileScreen(branchId: branchId),
        ),
      ),
    );
    for (var step = 0; step < 5; step++) {
      await tester.pump(const Duration(milliseconds: 20));
    }
    await tester.pumpAndSettle();
  }

  Future<void> share(WidgetTester tester, {String label = 'Share'}) async {
    await tester.tap(find.byTooltip(label));
    await tester.pumpAndSettle();
  }

  testWidgets('shares the name and category, then the profile URL', (tester) async {
    await openProfile(tester);

    await share(tester);

    expect(shared, ['Sri Ganesh Electricals · Electricians\n$_profileUrl']);
  });

  testWidgets("in Kannada: the Kannada names and the URL's kn locale", (tester) async {
    await openProfile(tester, locale: const Locale('kn'));

    await tester.tap(find.byIcon(Icons.share));
    await tester.pumpAndSettle();

    expect(shared, [
      'ಶ್ರೀ ಗಣೇಶ್ ಎಲೆಕ್ಟ್ರಿಕಲ್ಸ್ · ಎಲೆಕ್ಟ್ರಿಷಿಯನ್\n'
          '$_origin/kn/b/sri-ganesh-electricals-koramangala-$branchId',
    ]);
  });

  testWidgets("a service area's text has its first locality and no address (LOC-05, S-2)", (
    tester,
  ) async {
    await openProfile(tester, changes: {...serviceAreaChanges, 'categories': <Object>[]});

    await share(tester);

    expect(shared, ['Sri Ganesh Electricals · Koramangala\n$_profileUrl']);
  });

  testWidgets("a signed-in user's text holds no phone, address or point (ADR-12, S-2)", (
    tester,
  ) async {
    await openProfile(tester, isSignedIn: true, changes: signedInChanges);
    expect(find.textContaining('98450'), findsOneWidget);

    await share(tester);

    expect(shared, hasLength(1));
    for (final privateValue in ['98450', '9845012345', '80 Feet Road', '12.935', '77.624']) {
      expect(shared.single, isNot(contains(privateValue)));
    }
  });

  testWidgets('that fails is reported by type only, never with the text (CS-17)', (tester) async {
    await openProfile(tester);
    tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(
      _shareChannel,
      (_) async => throw PlatformException(code: 'no_target', message: 'Sri Ganesh Electricals'),
    );

    await share(tester);

    final reported = tester.takeException();
    expect(reported, PlatformException);
    expect('$reported', isNot(contains('Sri Ganesh')));
  });

  testWidgets('is hidden without an https web site for this build (§9)', (tester) async {
    await openProfile(tester, origin: null);

    expect(find.byIcon(Icons.share), findsNothing);
  });

  testWidgets('is hidden for a slug of another form (S-4)', (tester) async {
    await openProfile(tester, changes: const {'slug': 'javascript:alert(1)'});

    expect(find.text('Sri Ganesh Electricals'), findsOneWidget);
    expect(find.byIcon(Icons.share), findsNothing);
  });

  testWidgets('is not offered while the profile is read again after a sign-in (S-1)', (
    tester,
  ) async {
    final signedInAnswer = Completer<Object?>();
    await openProfile(
      tester,
      answer: () => api.requests.last.headers['Authorization'] == null
          ? branchAnswer()
          : signedInAnswer.future,
    );
    expect(find.byIcon(Icons.share), findsOneWidget);
    final container = ProviderScope.containerOf(tester.element(find.byType(BranchProfileScreen)));

    unawaited(container.read(sessionProvider.notifier).signInWithCode('c-1', '123456'));
    await tester.pumpAndSettle();

    expect(find.bySemanticsLabel('Loading…'), findsOneWidget);
    expect(find.byIcon(Icons.share), findsNothing);
    signedInAnswer.complete(branchAnswer(changes: signedInChanges));
    await tester.pumpAndSettle();
    expect(find.byIcon(Icons.share), findsOneWidget);
  });

  testWidgets('is not offered while the profile is read, or when it is not available', (
    tester,
  ) async {
    final held = Completer<Object?>();
    await openProfile(tester, answer: () => held.future);
    expect(find.byIcon(Icons.share), findsNothing);

    held.complete(problem(404, 'not_found'));
    await tester.pumpAndSettle();
    expect(find.text('This listing is no longer available'), findsOneWidget);
    expect(find.byIcon(Icons.share), findsNothing);
  });
}
