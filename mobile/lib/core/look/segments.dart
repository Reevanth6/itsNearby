import 'package:material_ui/material_ui.dart';

import 'brand_colors.dart';
import 'fitting_row.dart';

/// One choice out of a few, side by side in one frame with the chosen one in ink; a list of radio
/// buttons where the letters leave no room. Flutter's own gives every part the widest one's width,
/// which a phone 360 dp wide hasn't got (ST-097).
class Segments<T extends Object> extends StatelessWidget {
  const Segments({super.key, required this.labels, required this.chosen, required this.onChosen});

  /// Each choice with its words, in order.
  final Map<T, String> labels;
  final T chosen;
  final ValueChanged<T> onChosen;

  static const _sidePadding = 8.0;

  @override
  Widget build(BuildContext context) {
    final colors = BrandColors.of(context);
    return Material(
      color: colors.card,
      clipBehavior: Clip.antiAlias,
      shape: RoundedRectangleBorder(
        borderRadius: const BorderRadius.all(Radius.circular(12)),
        side: BorderSide(color: colors.edge),
      ),
      child: FittingRow(
        style: Theme.of(context).textTheme.labelMedium,
        gap: 0,
        items: [
          for (final MapEntry(key: value, value: label) in labels.entries)
            (
              words: label,
              besides: _sidePadding * 2,
              child: _Segment(
                label: label,
                isChosen: value == chosen,
                isFirst: value == labels.keys.first,
                onTap: () => onChosen(value),
              ),
            ),
        ],
        instead: RadioGroup<T>(
          groupValue: chosen,
          // A radio only ever chooses its value; none can be cleared.
          onChanged: (value) => onChosen(value!),
          child: Column(
            children: [
              for (final MapEntry(key: value, value: label) in labels.entries)
                RadioListTile<T>(value: value, title: Text(label)),
            ],
          ),
        ),
      ),
    );
  }
}

class _Segment extends StatelessWidget {
  const _Segment({
    required this.label,
    required this.isChosen,
    required this.isFirst,
    required this.onTap,
  });

  final String label;
  final bool isChosen;
  final bool isFirst;
  final VoidCallback onTap;

  @override
  Widget build(BuildContext context) {
    final colors = BrandColors.of(context);
    return Semantics(
      container: true,
      inMutuallyExclusiveGroup: true,
      checked: isChosen,
      child: Material(
        color: isChosen ? colors.ink : colors.card,
        shape: isFirst ? null : Border(left: BorderSide(color: colors.edge)),
        child: InkWell(
          onTap: onTap,
          child: SizedBox(
            height: 48,
            child: Center(
              child: Text(
                label,
                style: Theme.of(context).textTheme.labelMedium
                    ?.copyWith(color: isChosen ? colors.card : colors.ink),
              ),
            ),
          ),
        ),
      ),
    );
  }
}
