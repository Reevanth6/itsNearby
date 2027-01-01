import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';

/// Up to this size of letters the search page's header fits as it is drawn on a phone 360 dp wide
/// (`results_header_test.dart`).
const _largestSideBySideScale = 1.3;

/// Whether the phone's letters leave room to put things side by side, as they are drawn; larger
/// ones get a line each.
bool hasRoomBeside(BuildContext context) =>
    MediaQuery.textScalerOf(context).scale(1) <= _largestSideBySideScale;

/// The pin and the wordmark (DEC-081). They are drawn, so they change with the name: the files come
/// from the web's own (`Docs/marketing/brand/render-icons.cjs`). Read out as the app's name, which
/// a bar's title takes as its own: an image's own label would stand apart from it.
class BrandLogo extends StatelessWidget {
  const BrandLogo({super.key});

  static const size = Size(114, 28);

  @override
  Widget build(BuildContext context) {
    final isDark = Theme.of(context).brightness == Brightness.dark;
    return Semantics(
      label: AppLocalizations.of(context).appName,
      child: Image.asset(
        isDark ? 'assets/brand/logo_dark.png' : 'assets/brand/logo.png',
        width: size.width,
        height: size.height,
        excludeFromSemantics: true,
      ),
    );
  }
}

/// The top bar of a customer's page: Back when there is a page before, the logo and the name, then
/// [actions] (owner, 2026-12-26, DEC-095). The page says its own name in a [PageTitle], which a
/// screen reader reads when it opens; on the home, which has none, that is the logo.
class BrandBar extends StatelessWidget implements PreferredSizeWidget {
  const BrandBar({super.key, this.actions = const []});

  final List<Widget> actions;

  @override
  Size get preferredSize => const Size.fromHeight(kToolbarHeight);

  @override
  Widget build(BuildContext context) {
    final hasBack = Navigator.of(context).canPop();
    return AppBar(
      titleSpacing: hasBack ? 0 : NavigationToolbar.kMiddleSpacing,
      excludeHeaderSemantics: hasBack,
      title: const BrandLogo(),
      actions: actions,
    );
  }
}

/// A page's name in a bar with Back: a long one gets smaller before it is cut (the bar itself holds
/// the letters to about a third larger).
class BarTitle extends StatelessWidget {
  const BarTitle(this.text, {super.key});

  final String text;

  @override
  Widget build(BuildContext context) => FittedBox(fit: BoxFit.scaleDown, child: Text(text));
}

/// A page's name under its [BrandBar]: a heading, and what TalkBack says as the page opens.
class PageTitle extends StatelessWidget {
  const PageTitle(this.text, {super.key});

  final String text;

  @override
  Widget build(BuildContext context) => Semantics(
    header: true,
    namesRoute: true,
    child: Text(text, style: Theme.of(context).textTheme.headlineSmall),
  );
}
