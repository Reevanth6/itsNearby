import 'package:material_ui/material_ui.dart';

import '../../../core/look/info_card.dart';
import '../../../core/look/state_label.dart';
import '../../../core/offers/public_offer.dart';
import '../../../core/profile/public_branch.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../profile/branch_profile_screen.dart';
import '../profile/open_state.dart';
import '../profile/profile_banners.dart';
import '../results/rental_text.dart';
import 'fact_text.dart';
import 'offer_text.dart';

// The cards of an offer's page (offer_view.dart), in the order it shows them.

/// The price with how sure it is, then the stock or whether a rental can be had, each with its own
/// confirmation (UX-DS-04, CAT-06), and how long it is listed.
class OfferPrice extends StatelessWidget {
  const OfferPrice({super.key, required this.detail, required this.now});

  final OfferDetail detail;
  final DateTime now;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final theme = Theme.of(context).textTheme;
    final offer = detail.offer;
    final rental = offer.rental;
    final details = [
      ?priceConfirmedText(strings, offer.price, now),
      ...priceNotes(strings, offer.price, mrpInr: detail.mrpInr),
    ].join(' · ');
    return InfoCard(
      children: [
        MergeSemantics(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text.rich(
                TextSpan(
                  children: [
                    TextSpan(text: priceText(strings, offer.price), style: theme.headlineSmall),
                    // A PG's rent is a person's, not the room's (ST-114).
                    if (rental?.stay?.guests != null)
                      TextSpan(text: ' ${strings.offerPerPerson}', style: theme.bodySmall),
                  ],
                ),
              ),
              if (details.isNotEmpty) Text(details, style: theme.bodySmall),
            ],
          ),
        ),
        if (offer.stock case final stock?)
          if (stockLabel(strings, stock, now) case final label?)
            Align(
              alignment: AlignmentDirectional.centerStart,
              child: StateLabel(label.text, tone: label.tone),
            ),
        if (rental != null)
          Wrap(
            spacing: 8,
            runSpacing: 4,
            crossAxisAlignment: WrapCrossAlignment.center,
            children: [
              StateLabel(
                rentalStateText(strings, rental, now: now, isKept: false),
                tone: rentalTone(rental.state),
              ),
              Text(rentalNote(strings, rental, now), style: theme.bodySmall),
            ],
          ),
        if (offer.validUntil case final moment?)
          Text(
            strings.offerListedUntil(fullDateText(strings.localeName, moment)),
            style: theme.bodySmall,
          ),
      ],
    );
  }
}

/// A rental's terms (ST-110, RENT-02), or a room's (ST-114). The deposit is the shop's own matter.
class RentalTermsCard extends StatelessWidget {
  const RentalTermsCard({super.key, required this.terms, required this.stay});

  final RentalTerms terms;

  /// Null for a rental that is no room.
  final CardStay? stay;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final isStay = stay != null;
    // Only a PG is asked who can stay, a service apartment isn't.
    final note = switch (stay) {
      null => strings.offerRentalDepositNote(strings.appName),
      CardStay(guests: null) => strings.offerHostDepositNote(strings.appName),
      _ => strings.offerStayDepositNote(strings.appName),
    };
    return InfoCard(
      title: isStay ? strings.offerStay : strings.offerRental,
      children: [
        if (terms.sharing case final sharing?) _Term(strings.offerStaySharing, [sharing]),
        if (terms.included.isNotEmpty) _Term(strings.offerStayIncluded, terms.included),
        if (terms.minimum case final minimum?)
          _Term(isStay ? strings.offerStayMinimum : strings.offerRentalMinimum, [minimum]),
        if (terms.deposit case final deposit?)
          _Term(strings.offerRentalDeposit, [depositText(deposit)], note: note),
        if (terms.bring.isNotEmpty) _Term(strings.offerRentalBring, terms.bring),
      ],
    );
  }
}

/// A term's name, and what it is: one thing, or a list with a dot before each.
class _Term extends StatelessWidget {
  const _Term(this.label, this.values, {this.note});

  final String label;
  final List<String> values;
  final String? note;

  @override
  Widget build(BuildContext context) {
    final muted = Theme.of(context).textTheme.bodySmall;
    const strong = TextStyle(fontWeight: FontWeight.w600);
    return MergeSemantics(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(label, style: muted),
          if (values.length == 1)
            Text(values.single, style: strong)
          else
            for (final value in values)
              Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  const ExcludeSemantics(child: Text('•  ', style: strong)),
                  Expanded(child: Text(value, style: strong)),
                ],
              ),
          if (note case final note?) Text(note, style: muted),
        ],
      ),
    );
  }
}

/// Who sells it, with the way to its page, and whether it is open. Never an address: the business's
/// page shows what may be shown (LOC-05).
class SellerCard extends StatelessWidget {
  const SellerCard({super.key, required this.detail, required this.branch, required this.now});

  final OfferDetail detail;
  final PublicBranch branch;
  final DateTime now;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final locality = detail.seller.localityName;
    // A PG that shows no address says to call for it: people live there (ST-114, DEC-091).
    final isPrivateStay =
        branch.isStay && branch.locationType == LocationType.serviceAreaOnly && branch.hasPhone;
    final where = switch ((isPrivateStay, locality)) {
      (true, final locality?) => strings.stayArea(locality),
      (true, null) => strings.stayCallForAddress,
      (false, _) => locality,
    };
    final state = openStateOf(strings, branch, now);
    return InfoCard(
      title: sellerHeading(strings, detail),
      children: [
        Align(
          alignment: AlignmentDirectional.centerStart,
          child: TextButton(
            style: TextButton.styleFrom(padding: EdgeInsets.zero),
            onPressed: () => BranchProfileScreen.open(context, branch.id),
            child: Text(detail.seller.name),
          ),
        ),
        if (where != null) Text(where, style: Theme.of(context).textTheme.bodySmall),
        Wrap(
          spacing: 6,
          runSpacing: 6,
          children: [
            if (branch.isVerifiedProvider)
              StateLabel(
                strings.trustVerifiedProvider,
                tone: LabelTone.verified,
                icon: Icons.check,
              ),
            if (!isClosedForGood(branch)) ...[
              if (branch.hours.openNow != null) StateLabel(state.open, tone: state.openTone),
              if (state.live case final live?) StateLabel(live, tone: state.liveTone),
            ],
          ],
        ),
      ],
    );
  }
}

/// Class batches, for information: nothing is booked here (08 G-3, D001).
class BatchesCard extends StatelessWidget {
  const BatchesCard({super.key, required this.batches});

  final List<OfferBatch> batches;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return InfoCard(
      title: strings.offerBatches,
      children: [
        Text(strings.offerBatchesInfo),
        for (final batch in batches) _batch(strings, batch),
      ],
    );
  }

  Widget _batch(AppLocalizations strings, OfferBatch batch) {
    final (:days, :times) = batchText(strings, batch);
    return MergeSemantics(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(days, style: const TextStyle(fontWeight: FontWeight.w600)),
          Text(times),
          if (batch.note case final note?) Text(note),
        ],
      ),
    );
  }
}
