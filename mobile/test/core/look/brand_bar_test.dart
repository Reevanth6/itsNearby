import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/look/brand_bar.dart';
import 'package:itsnearby/core/look/brand_theme.dart';
import 'package:itsnearby/core/look/state_label.dart';
import 'package:itsnearby/l10n/generated/app_localizations.dart';
import 'package:material_ui/material_ui.dart';

// DEC-095: every customer page has the logo and the name on top.

Future<void> pumpPage(
  WidgetTester tester,
  Widget page, {
  Brightness brightness = Brightness.light,
  double textScale = 1,
}) async {
  tester.platformDispatcher.textScaleFactorTestValue = textScale;
  addTearDown(tester.platformDispatcher.clearTextScaleFactorTestValue);
  await tester.pumpWidget(
    MaterialApp(
      theme: brandTheme(brightness),
      localizationsDelegates: AppLocalizations.localizationsDelegates,
      home: page,
    ),
  );
}

String logoFile(WidgetTester tester) =>
    (tester.widget<Image>(find.byType(Image)).image as AssetImage).assetName;

void main() {
  // The bar's room is measured in the app's own letters; the tests' font is far wider.
  setUpAll(() async {
    final inter = FontLoader('Inter')..addFont(rootBundle.load('assets/fonts/Inter-SemiBold.ttf'));
    await inter.load();
  });

  testWidgets('the logo is the one for the ground it stands on, and is read as the name', (
    tester,
  ) async {
    await pumpPage(tester, const Scaffold(appBar: BrandBar()));
    expect(logoFile(tester), 'assets/brand/logo.png');
    expect(find.bySemanticsLabel('PeekNear'), findsOneWidget);

    await tester.pumpWidget(const SizedBox());
    await pumpPage(tester, const Scaffold(appBar: BrandBar()), brightness: Brightness.dark);
    expect(logoFile(tester), 'assets/brand/logo_dark.png');
  });

  testWidgets(
    'with letters twice the size on a small phone, the home’s bar leaves the logo whole',
    (tester) async {
      tester.view.physicalSize = const Size(320, 640);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.reset);
      final signIn = TextButton(onPressed: () {}, child: const Text('Sign in'));
      final legal = IconButton(onPressed: () {}, icon: const Icon(Icons.policy_outlined));

      await pumpPage(tester, Scaffold(appBar: BrandBar(actions: [legal, signIn])), textScale: 2);

      expect(tester.takeException(), isNull);
      expect(tester.getSize(find.byType(BrandLogo)), const Size(114, 28));
      expect(
        tester.getRect(find.byType(BrandLogo)).overlaps(tester.getRect(find.byType(IconButton))),
        isFalse,
      );
    },
  );

  testWidgets('a long name in a bar with Back gets smaller, and is not cut', (tester) async {
    tester.view.physicalSize = const Size(320, 640);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    const title = 'Holidays & special hours of the shop';

    await pumpPage(
      tester,
      Scaffold(
        appBar: AppBar(leading: const BackButton(), title: const BarTitle(title)),
      ),
      textScale: 2,
    );

    final shown = tester.getRect(find.text(title));
    expect(shown.right, lessThanOrEqualTo(320));
    expect(shown.width, lessThan(tester.getSize(find.text(title)).width), reason: 'scaled down');
  });

  testWidgets('a page is named by its title, the home by the logo (WCAG 2.4.2)', (tester) async {
    final semantics = tester.ensureSemantics();
    await pumpPage(
      tester,
      Builder(
        builder: (context) => Scaffold(
          appBar: const BrandBar(),
          body: TextButton(
            onPressed: () => Navigator.of(context).push(
              MaterialPageRoute<void>(
                builder: (_) =>
                    const Scaffold(appBar: BrandBar(), body: PageTitle('Sri Ganesh Mobiles')),
              ),
            ),
            child: const Text('open'),
          ),
        ),
      ),
    );
    bool isHeading(Finder finder) =>
        tester.getSemantics(finder).getSemanticsData().flagsCollection.isHeader;
    expect(isHeading(find.byType(BrandLogo)), isTrue);

    await tester.tap(find.text('open'));
    await tester.pumpAndSettle();

    expect(find.byType(BackButton), findsOneWidget);
    expect(isHeading(find.byType(BrandLogo)), isFalse);
    final title = tester.getSemantics(find.text('Sri Ganesh Mobiles')).getSemanticsData();
    expect(title.flagsCollection.isHeader, isTrue);
    expect(title.flagsCollection.namesRoute, isTrue);
    semantics.dispose();
  });

  for (final brightness in Brightness.values) {
    testWidgets('a ${brightness.name} label says its state in words, on its own ground', (
      tester,
    ) async {
      await pumpPage(
        tester,
        Scaffold(
          body: Column(
            children: [
              for (final tone in LabelTone.values)
                StateLabel(tone.name, tone: tone, icon: Icons.check),
            ],
          ),
        ),
        brightness: brightness,
      );

      final grounds = {
        for (final box in tester.widgetList<DecoratedBox>(
          find.descendant(of: find.byType(StateLabel), matching: find.byType(DecoratedBox)),
        ))
          (box.decoration as BoxDecoration).color,
      };
      expect(grounds, hasLength(LabelTone.values.length));
      for (final tone in LabelTone.values) {
        expect(find.text(tone.name), findsOneWidget);
      }
    });
  }

  testWidgets('a long label wraps within a narrow screen', (tester) async {
    await pumpPage(
      tester,
      const Scaffold(
        body: SizedBox(
          width: 160,
          child: StateLabel('Availability not recently confirmed', tone: LabelTone.plain),
        ),
      ),
      textScale: 2,
    );

    expect(tester.takeException(), isNull);
    expect(tester.getSize(find.byType(StateLabel)).width, lessThanOrEqualTo(160));
  });
}
