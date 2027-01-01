import 'package:material_ui/material_ui.dart';

/// A control of a [FittingRow]: its words, and what stands beside them (its padding, an icon).
typedef FittingItem = ({String words, double besides, Widget child});

/// Controls side by side, each as wide as its words need, so that none breaks inside a word; on a
/// line each, or as [instead] draws them, where the letters or the phone leave too little room
/// (ST-097).
class FittingRow extends StatelessWidget {
  const FittingRow({
    super.key,
    required this.items,
    required this.style,
    this.gap = 8,
    this.spare = 0,
    this.instead,
  });

  final List<FittingItem> items;

  /// What the words are drawn in.
  final TextStyle? style;
  final double gap;

  /// Room kept for what may still come beside a word, so that it never turns the line into a list.
  final double spare;
  final Widget? instead;

  @override
  Widget build(BuildContext context) {
    final widths = [for (final item in items) _wordsWidth(context, item.words) + item.besides];
    final needed = widths.fold(spare + gap * (items.length - 1), (sum, width) => sum + width);
    final children = [for (final item in items) item.child];
    return LayoutBuilder(
      builder: (context, box) => needed <= box.maxWidth
          ? Row(
              spacing: gap,
              children: [
                for (final (index, child) in children.indexed)
                  Expanded(flex: widths[index].ceil(), child: child),
              ],
            )
          : instead ??
                Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  spacing: gap,
                  children: children,
                ),
    );
  }

  double _wordsWidth(BuildContext context, String words) {
    final painter = TextPainter(
      text: TextSpan(text: words, style: style),
      textDirection: Directionality.of(context),
      textScaler: MediaQuery.textScalerOf(context),
    )..layout();
    final width = painter.width;
    painter.dispose();
    return width;
  }
}
