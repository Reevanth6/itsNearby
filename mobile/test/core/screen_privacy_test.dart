import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/screen_privacy.dart';
import 'package:material_ui/material_ui.dart';

// Security scan 2026-12-26 (owner, 2026-12-27): a screen that shows a sign-in code or a claim's
// documents is kept out of screenshots, recordings and the recent apps thumbnail while it is open.
void main() {
  final asked = <Object?>[];

  // The count of open screens is the process's: a test that failed with one open mustn't leave it.
  setUp(ScreenPrivacy.debugReset);

  void answer(WidgetTester tester) {
    asked.clear();
    tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(ScreenPrivacy.channel, (
      call,
    ) async {
      expect(call.method, 'setSecure');
      asked.add(call.arguments);
      return null;
    });
    addTearDown(
      () => tester.binding.defaultBinaryMessenger.setMockMethodCallHandler(
        ScreenPrivacy.channel,
        null,
      ),
    );
  }

  Widget app({required bool isShown, bool isSecondShown = false}) => MaterialApp(
    home: Column(
      children: [
        if (isShown) const PrivateScreen(child: Text('code')),
        if (isSecondShown) const PrivateScreen(child: Text('documents')),
      ],
    ),
  );

  testWidgets('the window is private while the screen is shown, and no longer after', (
    tester,
  ) async {
    answer(tester);

    await tester.pumpWidget(app(isShown: true));
    expect(find.text('code'), findsOneWidget);
    expect(asked, [true]);

    await tester.pumpWidget(app(isShown: false));
    expect(asked, [true, false]);
  }, variant: TargetPlatformVariant.only(TargetPlatform.android));

  testWidgets('it stays private until the last such screen is gone, asked once each way', (
    tester,
  ) async {
    answer(tester);

    await tester.pumpWidget(app(isShown: true));
    await tester.pumpWidget(app(isShown: true, isSecondShown: true));
    await tester.pumpWidget(app(isShown: false, isSecondShown: true));
    expect(asked, [true]);

    await tester.pumpWidget(app(isShown: false));
    expect(asked, [true, false]);
  }, variant: TargetPlatformVariant.only(TargetPlatform.android));

  testWidgets('nothing is asked of a platform that has no such switch', (tester) async {
    answer(tester);

    await tester.pumpWidget(app(isShown: true));
    await tester.pumpWidget(app(isShown: false));

    expect(asked, isEmpty);
  }, variant: TargetPlatformVariant.only(TargetPlatform.iOS));

  testWidgets('a window that does not answer breaks nothing', (tester) async {
    // An engine without its activity (nothing registered on the channel) answers with nothing,
    // which the channel reports as a missing plugin. Asked directly, so that a failure is this
    // test's and not lost with a future nobody waits for.
    final messenger = tester.binding.defaultBinaryMessenger;
    messenger.setMockMessageHandler(ScreenPrivacy.channel.name, (_) async => null);
    addTearDown(() => messenger.setMockMessageHandler(ScreenPrivacy.channel.name, null));

    await expectLater(ScreenPrivacy.hold(), completes);
    await expectLater(ScreenPrivacy.release(), completes);
  }, variant: TargetPlatformVariant.only(TargetPlatform.android));
}
