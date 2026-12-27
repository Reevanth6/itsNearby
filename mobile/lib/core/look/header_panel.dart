import 'package:material_ui/material_ui.dart';

import 'brand_colors.dart';

/// What stays under the top bar of a page, on the bar's white ground, with its line below: a search
/// box, or chips.
class HeaderPanel extends StatelessWidget {
  const HeaderPanel({super.key, required this.child});

  final Widget child;

  @override
  Widget build(BuildContext context) {
    final colors = BrandColors.of(context);
    return Material(
      color: colors.card,
      shape: Border(bottom: BorderSide(color: colors.hairline)),
      child: child,
    );
  }
}
