import 'package:material_ui/material_ui.dart';

import '../../../core/look/brand_colors.dart';
import '../../../core/look/state_label.dart';
import '../../../core/offers/public_offer.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../results/rental_text.dart';
import 'fact_text.dart';
import 'offer_screen.dart';
import 'price_block.dart';

/// One product or service of a business, on its page and in its list (ST-066 design §3, SCR-MC-07):
/// a tap opens its own page. Read as one: what it is, its price and stock, each with how sure it
/// is.
class OfferRow extends StatelessWidget {
  const OfferRow({
    super.key,
    required this.offer,
    required this.branchId,
    required this.now,
    this.hasLine = true,
  });

  final PublicOffer offer;
  final String branchId;
  final DateTime now;

  /// A line over it, from what stands above.
  final bool hasLine;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final theme = Theme.of(context).textTheme;
    final price = priceText(strings, offer.price);
    final priceDetails = [
      ?priceConfirmedText(strings, offer.price, now),
      ...priceNotes(strings, offer.price),
    ];
    final kind = [offer.brand, offer.model].nonNulls.join(' · ');
    final rental = offer.rental;
    final labels = [
      if (offer.stock case final stock?) ?stockLabel(strings, stock, now),
      if (rental != null) ...[
        if (stayGuestsText(strings, rental) case final guests?)
          (text: guests, tone: LabelTone.guests),
        (
          text: rentalStateText(strings, rental, now: now, isKept: false),
          tone: rentalTone(rental.state),
        ),
      ],
    ];
    final until = switch (offer.validUntil) {
      final moment? => strings.offerListedUntil(fullDateText(strings.localeName, moment)),
      null => null,
    };
    void open() => OfferScreen.open(context, offerId: offer.id, branchId: branchId);
    return Semantics(
      container: true,
      button: true,
      label: [
        offer.title,
        if (kind.isNotEmpty) kind,
        price,
        ...priceDetails,
        for (final label in labels) label.text,
        ?until,
      ].join(', '),
      onTap: open,
      child: ExcludeSemantics(
        child: InkWell(
          onTap: open,
          child: Container(
            constraints: const BoxConstraints(minHeight: 48),
            decoration: hasLine
                ? BoxDecoration(
                    border: Border(top: BorderSide(color: BrandColors.of(context).hairline)),
                  )
                : null,
            padding: const EdgeInsets.symmetric(vertical: 12),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              spacing: 6,
              children: [
                TitleWithPrice(title: offer.title, price: price, priceDetails: priceDetails),
                if (kind.isNotEmpty) Text(kind, style: theme.bodySmall),
                if (labels.isNotEmpty)
                  Wrap(
                    spacing: 6,
                    runSpacing: 6,
                    children: [
                      for (final label in labels) StateLabel(label.text, tone: label.tone),
                    ],
                  ),
                if (until != null) Text(until, style: theme.bodySmall),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
