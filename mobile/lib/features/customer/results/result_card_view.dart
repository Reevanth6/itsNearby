import 'package:material_ui/material_ui.dart';

import '../../../core/isolated.dart';
import '../../../core/look/state_label.dart';
import '../../../core/search/search_page.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../offers/fact_text.dart';
import '../offers/offer_screen.dart';
import '../offers/price_block.dart';
import '../profile/branch_profile_screen.dart';
import '../profile/hours_text.dart';
import '../verified_mark.dart';
import 'card_contact_buttons.dart';
import 'rental_text.dart';
import 'result_text.dart';

/// One result (UX `ResultCard.ExactOffer`, `.Business`, `.PotentialSeller`), read as one semantic
/// node (02 §2.1 `a11y.result_card`): what it is, its price, stock, where, and its labels. It
/// shows what the API sends and nothing about a plan or payment (SRCH-04.1). A tap opens the offer
/// (SCR-MC-08), or a business's page (SCR-MC-07); Call and Directions sit below it as their own
/// targets (design ST-043 §4).
class ResultCardView extends StatelessWidget {
  const ResultCardView({
    super.key,
    required this.card,
    required this.now,
    required this.rankPosition,
    this.isKept = false,
  });

  final ResultCard card;
  final DateTime now;

  /// 1-based, in the list as shown: sent with a contact tap (API-21.6).
  final int rankPosition;

  /// From a page kept for offline, so a rental can't be said to be available (INV-06), nor a
  /// business to be open.
  final bool isKept;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final muted = Theme.of(context).textTheme.bodySmall;
    final price = card.price;
    final priceLine = price == null ? null : priceText(strings, price);
    final priceDetails = [
      if (price != null) ...[
        ?priceConfirmedText(strings, price, now),
        ...priceNotes(strings, price),
      ],
    ];
    final rental = card.rental;
    final rentalAsks = rental == null ? null : rentalAsksText(strings, rental);
    final place = placeText(strings, card);
    // What an offer is, its title says; a business is known by its categories.
    final kind = card.offerId == null
        ? card.categories.map((category) => category.name).join(' · ')
        : [card.brand, card.model].nonNulls.join(' · ');
    final shopName = card.shopName;
    final where = [?card.localityName, ?place?.shown].join(' · ');
    final states = _statesOf(strings);
    final trust = trustLabels(strings, card);
    final rating = card.rating;
    final ratingLine = rating == null
        ? null
        : strings.cardRating(strings.appName, rating.average.toStringAsFixed(1), rating.count);

    // DEC-073 item 1: an offer's card opens the offer; its buttons stay the business's.
    void open() => switch (card.offerId) {
      final offerId? => OfferScreen.open(context, offerId: offerId, branchId: card.branchId),
      null => BranchProfileScreen.open(context, card.branchId),
    };

    final contact = card.contact;
    return Card(
      margin: const EdgeInsets.symmetric(horizontal: 16, vertical: 6),
      clipBehavior: Clip.antiAlias,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Semantics(
            container: true,
            button: true,
            // "~2.4 km" is said "About 2.4 km" (ST-051 UX §19); the visible text isn't read.
            label: [
              card.title,
              ?priceLine,
              ...priceDetails,
              for (final state in states) state.text,
              ?rentalAsks,
              ?shopName,
              ?card.localityName,
              ?place?.spoken,
              ...trust,
            ].join(', '),
            // The card's own semantics are left out below, so its tap is given here for TalkBack.
            onTap: open,
            customSemanticsActions: card.isVerifiedProvider ? verifiedMeaningAction(context) : null,
            child: ExcludeSemantics(
              child: InkWell(
                onTap: open,
                child: VerifiedMarkReach(
                  child: Padding(
                    padding: const EdgeInsets.all(16),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      spacing: 6,
                      children: [
                        // Price and stock each with their own freshness (UX-DS-04, CAT-06).
                        TitleWithPrice(
                          title: card.title,
                          price: priceLine,
                          priceDetails: priceDetails,
                        ),
                        if (kind.isNotEmpty) Text(kind, style: muted),
                        if (shopName != null || where.isNotEmpty) _ShopLine(shopName, where),
                        if (states.isNotEmpty || trust.isNotEmpty)
                          Wrap(
                            spacing: 6,
                            runSpacing: 6,
                            children: [
                              for (final state in states) StateLabel(state.text, tone: state.tone),
                              for (final label in trust) _trustLabel(strings, label),
                            ],
                          ),
                        if (rentalAsks != null) Text(rentalAsks, style: muted),
                        if (ratingLine != null) Text(ratingLine),
                        if (card.disclaimer case final disclaimer?) Text(disclaimer, style: muted),
                      ],
                    ),
                  ),
                ),
              ),
            ),
          ),
          if (contact != null)
            CardContactButtons(card: card, contact: contact, rankPosition: rankPosition),
        ],
      ),
    );
  }

  /// Stock, who can stay, whether a rental can be had, and whether the business is open, each on
  /// its colour.
  List<({String text, LabelTone tone})> _statesOf(AppLocalizations strings) {
    final rental = card.rental;
    return [
      if (card.stock case final stock?) ?stockLabel(strings, stock, now),
      if (rental != null) ...[
        if (stayGuestsText(strings, rental) case final guests?)
          (text: guests, tone: LabelTone.guests),
        _rentalState(strings, rental),
      ],
      if (card.hours case final hours? when !isKept)
        (
          text: cardOpenText(strings, hours, now),
          tone: hours.isOpen ? LabelTone.good : LabelTone.plain,
        ),
    ];
  }

  ({String text, LabelTone tone}) _rentalState(AppLocalizations strings, CardRental rental) {
    final words = rentalStateText(strings, rental, now: now, isKept: isKept);
    // Only what is current says when it was said, as on the web.
    final confirmed = rental.state == RentalState.available && !isKept
        ? confirmedAgoText(strings, rental.confirmedAt, now)
        : null;
    return (
      text: [words, ?confirmed].join(' · '),
      tone: isKept ? LabelTone.plain : rentalTone(rental.state),
    );
  }

  /// What was checked has a tick; the others are warnings (02 §1.1). The verified mark says what
  /// it means when tapped (BUG-101).
  Widget _trustLabel(AppLocalizations strings, String label) {
    if (label == strings.trustVerifiedProvider) return const VerifiedMark();
    final isChecked = label == strings.trustProviderConfirmed;
    return StateLabel(
      label,
      tone: isChecked ? LabelTone.verified : LabelTone.plain,
      icon: isChecked ? Icons.check : null,
    );
  }
}

/// "Sri Ganesh Mobiles", and under it "Indiranagar · 850 m": who sells it, and where.
class _ShopLine extends StatelessWidget {
  const _ShopLine(this.shopName, this.where);

  final String? shopName;
  final String where;

  @override
  Widget build(BuildContext context) => Text.rich(
    TextSpan(
      children: [
        if (shopName != null)
          TextSpan(
            text: isolated(shopName!),
            style: const TextStyle(fontWeight: FontWeight.w700),
          ),
        if (where.isNotEmpty)
          TextSpan(
            text: shopName == null ? where : '\n$where',
            style: shopName == null ? null : Theme.of(context).textTheme.bodySmall,
          ),
      ],
    ),
  );
}
