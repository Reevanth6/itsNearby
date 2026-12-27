import 'package:material_ui/material_ui.dart';

import '../../../core/look/brand_bar.dart';

/// What something is, with its price at the end of the line and under it how sure the price is:
/// on a search card and in a business's list. With large letters the price has a line of its own.
class TitleWithPrice extends StatelessWidget {
  const TitleWithPrice({
    super.key,
    required this.title,
    required this.price,
    required this.priceDetails,
  });

  static const _gap = 12.0;

  /// "Confirmed 2 days ago" on one line, and half of a card on a phone 360 dp wide at most.
  static const _maxPriceWidth = 152.0;

  final String title;

  /// Null for a business's own card, which has none.
  final String? price;

  /// The confirmation, then the notes: "Minimum 2 hours".
  final List<String> priceDetails;

  @override
  Widget build(BuildContext context) {
    final theme = Theme.of(context).textTheme;
    final heading = Text(title, style: theme.titleSmall);
    final price = this.price;
    if (price == null) return heading;
    final isBeside = hasRoomBeside(context);
    final align = isBeside ? TextAlign.end : TextAlign.start;
    final figures = Column(
      crossAxisAlignment: isBeside ? CrossAxisAlignment.end : CrossAxisAlignment.start,
      children: [
        Text(price, style: theme.titleMedium, textAlign: align),
        for (final detail in priceDetails) Text(detail, style: theme.bodySmall, textAlign: align),
      ],
    );
    if (!isBeside) {
      return Column(crossAxisAlignment: CrossAxisAlignment.start, children: [heading, figures]);
    }
    return Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      spacing: _gap,
      children: [
        Expanded(child: heading),
        ConstrainedBox(
          constraints: const BoxConstraints(maxWidth: _maxPriceWidth),
          child: figures,
        ),
      ],
    );
  }
}
