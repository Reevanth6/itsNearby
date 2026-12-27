import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/look/brand_bar.dart';
import '../../../core/look/info_card.dart';
import '../../../core/look/state_label.dart';
import '../../../core/offers/public_offer.dart';
import '../../../core/profile/public_branch.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../profile/profile_banners.dart';
import '../report/report_link.dart';
import '../results/rental_text.dart';
import 'offer_sections.dart';
import 'offer_text.dart';

/// One product or service (SCR-MC-08; ST-066 design §4, drawn 2026-12-26): what it is and costs, a
/// rental's or a room's terms, who sells it, then the rest. Nothing is booked or paid here
/// (INV-01).
class OfferView extends StatelessWidget {
  const OfferView({
    super.key,
    required this.detail,
    required this.branch,
    required this.category,
    required this.now,
  });

  final OfferDetail detail;
  final PublicBranch branch;

  /// Gives the category's name and the details' labels; the page shows without it (AC-14).
  final AsyncValue<OfferCategory> category;
  final DateTime now;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final muted = Theme.of(context).textTheme.bodySmall;
    final offer = detail.offer;
    final kind = [offer.brand, offer.model].nonNulls.join(' · ');
    final guests = switch (offer.rental) {
      final rental? => stayGuestsText(strings, rental),
      null => null,
    };
    // DEC-073 item 3: a business that closed for good sells nothing, so no price, stock or terms.
    final isForSale = !isClosedForGood(branch);
    final terms = isForSale && offer.rental != null ? rentalTermsOf(strings, detail) : null;
    final description = descriptionOf(detail, strings.localeName);
    // "Call to join" is no use for a closed business, whose calls are off.
    final hasBatches = isForSale && detail.batches.isNotEmpty;
    final serviceConfirmed = serviceConfirmedText(strings, detail, now);
    return ListView(
      padding: const EdgeInsets.all(16),
      children: [
        PageTitle(offer.title),
        if (kind.isNotEmpty) Text(kind, style: muted),
        if (category.value case final category?) Text(category.name, style: muted),
        if (guests != null)
          Padding(
            padding: const EdgeInsets.only(top: 8),
            child: Align(
              alignment: AlignmentDirectional.centerStart,
              child: StateLabel(guests, tone: LabelTone.guests),
            ),
          ),
        ProfileBanners(branch: branch),
        if (isForSale) OfferPrice(detail: detail, now: now),
        if (terms != null && !terms.isEmpty)
          RentalTermsCard(terms: terms, isStay: offer.rental?.stay != null),
        SellerCard(detail: detail, branch: branch, now: now),
        // Over the first of what it is about (design §12 item 6).
        if (serviceConfirmed != null && (description != null || hasDetails(detail) || hasBatches))
          Padding(
            padding: const EdgeInsets.only(top: 14),
            child: Text(serviceConfirmed, style: muted),
          ),
        if (description != null)
          InfoCard(title: strings.offerDescription, children: [Text(description)]),
        if (hasDetails(detail)) _Details(detail: detail, category: category),
        if (hasBatches) BatchesCard(batches: detail.batches),
        const SizedBox(height: 8),
        ReportLink(branch: branch, detail: detail),
      ],
    );
  }
}

/// The offer's details by the category's labels, or that they couldn't be loaded.
class _Details extends StatelessWidget {
  const _Details({required this.detail, required this.category});

  final OfferDetail detail;
  final AsyncValue<OfferCategory> category;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    if (category.isLoading) return const SizedBox.shrink();
    final known = category.hasError ? null : category.value;
    if (known == null) {
      return InfoCard(title: strings.offerDetails, children: [Text(strings.offerDetailsFailed)]);
    }
    final facts = offerFacts(strings, detail, known);
    if (facts.isEmpty) return const SizedBox.shrink();
    return InfoCard(
      title: strings.offerDetails,
      children: [for (final (:label, :value) in facts) FactLine(label: label, value: value)],
    );
  }
}
