import 'package:material_ui/material_ui.dart';

import 'brand_colors.dart';

/// What a label's colour stands for. The words always say it too (UX-DS-01).
enum LabelTone {
  good,
  careful,
  bad,
  plain,
  verified,
  guests;

  /// The colour of its words and of what they stand on.
  ({Color words, Color ground}) inColors(BrandColors colors) => switch (this) {
    good => (words: colors.good, ground: colors.goodGround),
    careful => (words: colors.careful, ground: colors.carefulGround),
    bad => (words: colors.bad, ground: colors.badGround),
    plain => (words: colors.ink, ground: colors.sunken),
    verified => (words: colors.verified, ground: colors.verifiedGround),
    guests => (words: colors.guests, ground: colors.guestsGround),
  };
}

/// A round label that isn't a control: a state or a mark of trust, in words, on its colour (ST-097
/// design §1). A long one wraps.
class StateLabel extends StatelessWidget {
  const StateLabel(this.text, {super.key, required this.tone, this.icon, this.isOnTint = false});

  final String text;
  final LabelTone tone;
  final IconData? icon;

  /// On a card of its own colour: it stands on white.
  final bool isOnTint;

  @override
  Widget build(BuildContext context) {
    final colors = BrandColors.of(context);
    final (:words, :ground) = tone.inColors(colors);
    return DecoratedBox(
      decoration: BoxDecoration(
        color: isOnTint ? colors.card : ground,
        borderRadius: BorderRadius.circular(14),
        border: tone == LabelTone.verified ? Border.all(color: words) : null,
      ),
      child: Padding(
        padding: const EdgeInsets.symmetric(horizontal: 11, vertical: 4),
        child: Row(
          mainAxisSize: MainAxisSize.min,
          children: [
            if (icon case final icon?) ...[
              Icon(icon, size: 16, color: words),
              const SizedBox(width: 6),
            ],
            Flexible(
              child: Text(
                text,
                style: Theme.of(context).textTheme.labelMedium?.copyWith(color: words),
              ),
            ),
          ],
        ),
      ),
    );
  }
}
