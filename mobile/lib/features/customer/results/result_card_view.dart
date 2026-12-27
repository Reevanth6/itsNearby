import 'package:material_ui/material_ui.dart';

import '../../../core/look/state_label.dart';
import '../../../core/search/search_page.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../profile/branch_profile_screen.dart';
import 'card_contact_buttons.dart';
import 'rental_text.dart';
import 'result_text.dart';

/// One result (UX `ResultCard.ExactOffer`, `.Business`, `.PotentialSeller`), read as one semantic
/// node (02 §2.1 `a11y.result_card`): what it is, its price, stock, where, and its labels. It
/// shows what the API sends and nothing about a plan or payment (SRCH-04.1). A tap opens the
/// branch's profile (SCR-MC-07, design ST-043 §1); Call and Directions sit below it as their own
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

  /// From a page kept for offline, so a rental can't be said to be available (INV-06).
  final bool isKept;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final theme = Theme.of(context);
    final muted = theme.textTheme.bodySmall;
    final price = card.price;
    final stock = card.stock;
    final priceLine = price == null ? null : priceText(strings, price);
    final stockLine = stock == null ? null : stockText(strings, stock);
    final rental = card.rental;
    final rentalLine = rental == null
        ? null
        : rentalStateText(strings, rental, now: now, isKept: isKept);
    // Only what is current says when it was said, as on the web.
    final rentalConfirmed = rental?.state == RentalState.available && !isKept
        ? _confirmed(strings, rental!.confirmedAt, Freshness.fresh)
        : null;
    final guests = rental == null ? null : stayGuestsText(strings, rental);
    final rentalAsks = rental == null ? null : rentalAsksText(strings, rental);
    final place = placeText(strings, card);
    final labels = trustLabels(strings, card);
    final kind = [card.brand, card.model, ...card.categories.map((category) => category.name)];
    final rating = card.rating;
    final ratingLine = rating == null
        ? null
        : strings.cardRating(strings.appName, rating.average.toStringAsFixed(1), rating.count);

    void openProfile() =>
        Navigator.of(context).restorablePush(BranchProfileScreen.route, arguments: card.branchId);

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
              priceLine,
              stockLine,
              guests,
              rentalLine,
              rentalAsks,
              place?.spoken,
              ...labels,
            ].nonNulls.join(', '),
            // The card's own semantics are left out below, so its tap is given here for TalkBack.
            onTap: openProfile,
            child: ExcludeSemantics(
              child: InkWell(
                onTap: openProfile,
                child: Padding(
                  padding: const EdgeInsets.all(12),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(card.title, style: theme.textTheme.titleMedium),
                      if (kind.nonNulls.isNotEmpty) Text(kind.nonNulls.join(' · '), style: muted),
                      // Price and stock each with their own freshness (UX-DS-04, CAT-06).
                      if (priceLine != null)
                        _Fact(
                          text: priceLine,
                          confirmed: _confirmed(strings, price!.confirmedAt, price.freshness),
                        ),
                      if (stockLine != null)
                        // Stale stock's own text says so, in place of the status (01 §3.3).
                        _Fact(
                          text: stockLine,
                          confirmed: stock!.freshness == Freshness.stale
                              ? null
                              : _confirmed(strings, stock.confirmedAt, stock.freshness),
                        ),
                      if (guests != null) _Fact(text: guests, confirmed: null),
                      if (rentalLine != null) _Fact(text: rentalLine, confirmed: rentalConfirmed),
                      if (rentalAsks != null) Text(rentalAsks, style: muted),
                      if (place != null) Text(place.shown),
                      if (ratingLine != null) Text(ratingLine),
                      if (card.disclaimer case final disclaimer?) Text(disclaimer, style: muted),
                      if (labels.isNotEmpty)
                        Padding(
                          padding: const EdgeInsets.only(top: 6),
                          child: Wrap(
                            spacing: 6,
                            runSpacing: 6,
                            children: [
                              for (final label in labels) StateLabel(label, tone: LabelTone.plain),
                            ],
                          ),
                        ),
                    ],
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

  String? _confirmed(AppLocalizations strings, String? confirmedAt, Freshness freshness) =>
      confirmedText(strings, confirmedAt: confirmedAt, freshness: freshness, now: now);
}

/// A price or a stock status, with when the provider last confirmed it.
class _Fact extends StatelessWidget {
  const _Fact({required this.text, required this.confirmed});

  final String text;
  final String? confirmed;

  @override
  Widget build(BuildContext context) => Text.rich(
    TextSpan(
      children: [
        TextSpan(
          text: text,
          style: const TextStyle(fontWeight: FontWeight.bold),
        ),
        if (confirmed != null)
          TextSpan(text: ' · $confirmed', style: Theme.of(context).textTheme.bodySmall),
      ],
    ),
  );
}
