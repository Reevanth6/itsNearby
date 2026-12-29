import 'package:material_ui/material_ui.dart';

import '../../../core/look/brand_bar.dart';

/// The words and icon of a contact button: small enough for "Call +91 98450 12345" and
/// "Directions" to share a line on a phone 360 dp wide. 48 dp high at least (NFR-11).
ButtonStyle contactButtonStyle(BuildContext context) => ButtonStyle(
  minimumSize: const WidgetStatePropertyAll(Size(48, 48)),
  padding: const WidgetStatePropertyAll(EdgeInsets.symmetric(horizontal: 10)),
  iconSize: const WidgetStatePropertyAll(18),
  textStyle: WidgetStatePropertyAll(
    Theme.of(context).textTheme.labelLarge?.copyWith(fontSize: 15, fontWeight: FontWeight.w700),
  ),
);

/// Contact buttons, two on a line, the first of them taking what the second leaves: Call and
/// Directions share one; of three, the first has a line of its own. With large letters each has.
class ContactLayout extends StatelessWidget {
  const ContactLayout({super.key, required this.buttons});

  final List<Widget> buttons;

  static const _gap = 8.0;

  @override
  Widget build(BuildContext context) {
    final isPaired = hasRoomBeside(context);
    final alone = isPaired ? buttons.length % 2 : buttons.length;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      spacing: _gap,
      children: [
        ...buttons.take(alone),
        for (var first = alone; first < buttons.length; first += 2)
          Row(
            spacing: _gap,
            children: [
              Expanded(child: buttons[first]),
              buttons[first + 1],
            ],
          ),
      ],
    );
  }
}
