import 'package:material_ui/material_ui.dart';

import '../../../core/look/info_card.dart';
import '../../../core/profile/public_branch.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../report/report_text.dart';
import 'branch_offers_screen.dart';
import 'offer_row.dart';

/// What a business sells, on its page (ST-066 design §3, SCR-MC-07's catalog section). A full
/// preview may not be everything, so only then "See all" leads to the list.
class ProfileOffers extends StatelessWidget {
  const ProfileOffers({super.key, required this.branch, required this.now});

  final PublicBranch branch;
  final DateTime now;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final preview = branch.offersPreview;
    return InfoCard(
      title: branch.isStay ? strings.offersRooms : strings.offersTitle,
      children: [
        if (preview.offers.isEmpty)
          Text(preview.isUnreadable ? strings.offersUnavailable : strings.offersEmpty)
        else
          Column(
            children: [
              for (final offer in preview.offers)
                OfferRow(offer: offer, branchId: branch.id, now: now),
            ],
          ),
        if (preview.mayHaveMore)
          Align(
            alignment: AlignmentDirectional.centerStart,
            child: TextButton(
              onPressed: () => BranchOffersScreen.open(context, branch.id),
              child: Text(
                strings.offersSeeAll,
                semanticsLabel: strings.offersSeeAllFrom(shopLine(branch, strings.localeName)),
              ),
            ),
          ),
      ],
    );
  }
}
