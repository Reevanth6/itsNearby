import 'package:material_ui/material_ui.dart';

import 'brand_colors.dart';

/// Amber for a page's one main button, an outline for the others.
class MainOrSecondButton extends StatelessWidget {
  const MainOrSecondButton({
    super.key,
    required this.isMain,
    required this.onPressed,
    required this.child,
  });

  final bool isMain;
  final VoidCallback onPressed;
  final Widget child;

  @override
  Widget build(BuildContext context) => isMain
      ? FilledButton(onPressed: onPressed, child: child)
      : OutlinedButton(
          // Its card is tinted.
          style: OutlinedButton.styleFrom(backgroundColor: BrandColors.of(context).card),
          onPressed: onPressed,
          child: child,
        );
}
