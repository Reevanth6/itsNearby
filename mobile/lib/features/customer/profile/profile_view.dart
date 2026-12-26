import 'package:material_ui/material_ui.dart';

import '../../../core/look/brand_bar.dart';
import '../../../core/look/brand_colors.dart';
import '../../../core/look/info_card.dart';
import '../../../core/look/state_label.dart';
import '../../../core/profile/public_branch.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../offers/profile_offers.dart';
import '../report/report_link.dart';
import 'open_state.dart';
import 'profile_banners.dart';
import 'profile_hours_section.dart';

/// SCR-MC-07's body (design ST-043 §3, ST-066 §5; drawn 2026-12-26): the header, the closed and
/// unmanaged banners, open now with where the business is, the description, what it sells, and its
/// hours. No map (ADR-13), no distance (the API sends none), and nothing about a plan or payment
/// (D010).
class ProfileView extends StatelessWidget {
  const ProfileView({super.key, required this.branch, required this.now});

  final PublicBranch branch;
  final DateTime now;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final localeName = strings.localeName;
    final theme = Theme.of(context);
    final names = namesOf(branch, localeName);
    final description = branch.description;

    return ListView(
      padding: const EdgeInsets.all(16),
      children: [
        PageTitle(names.name),
        if (names.businessName != names.name) Text(names.businessName),
        if (branch.categories.isNotEmpty)
          Text(
            branch.categories.map((category) => categoryName(category, localeName)).join(' · '),
            style: theme.textTheme.bodySmall,
          ),
        if (branch.isVerifiedProvider)
          Padding(
            padding: const EdgeInsets.only(top: 8),
            child: Align(
              alignment: AlignmentDirectional.centerStart,
              child: StateLabel(
                strings.trustVerifiedProvider,
                tone: LabelTone.verified,
                icon: Icons.check,
              ),
            ),
          ),
        ProfileBanners(branch: branch),
        InfoCard(
          children: [
            _OpenNow(branch: branch, now: now),
            _Location(branch: branch),
          ],
        ),
        if (description != null)
          Padding(padding: const EdgeInsets.only(top: 14), child: Text(description)),
        // DEC-073 item 3: nothing of a business that closed for good is for sale.
        if (!isClosedForGood(branch)) ProfileOffers(branch: branch, now: now),
        ProfileHoursSection(hours: branch.hours),
        const SizedBox(height: 8),
        ReportLink(branch: branch),
      ],
    );
  }
}

/// Open or closed, and until when, on its colour; then the live status the provider set (PROV-06).
class _OpenNow extends StatelessWidget {
  const _OpenNow({required this.branch, required this.now});

  final PublicBranch branch;
  final DateTime now;

  @override
  Widget build(BuildContext context) {
    final state = openStateOf(AppLocalizations.of(context), branch, now);
    final (:words, :ground) = state.openTone.inColors(BrandColors.of(context));
    return Semantics(
      liveRegion: true,
      container: true,
      child: DecoratedBox(
        decoration: BoxDecoration(color: ground, borderRadius: BorderRadius.circular(12)),
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 12),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                state.open,
                style: TextStyle(color: words, fontWeight: FontWeight.w700),
              ),
              if (state.live case final live?) Text(live, style: TextStyle(color: words)),
            ],
          ),
        ),
      ),
    );
  }
}

/// The branch's and the business's names in the app's language (UX-I18N-03): Kannada when given.
({String name, String businessName}) namesOf(PublicBranch branch, String localeName) =>
    localeName == 'kn'
    ? (
        name: branch.nameKn ?? branch.name,
        businessName: branch.businessNameKn ?? branch.businessName,
      )
    : (name: branch.name, businessName: branch.businessName);

/// A category's name in the app's language.
String categoryName(ProfileCategory category, String localeName) =>
    localeName == 'kn' ? category.nameKn ?? category.name : category.name;

/// Where the business is (LOC-05): a storefront's public address; a service area only the
/// localities it serves and a whole-km radius; a hybrid both, its area as "Also serves". A PG that
/// shows only its area says the locality it is in, if one is known, and to call for the address
/// (ST-114, DEC-091).
class _Location extends StatelessWidget {
  const _Location({required this.branch});

  final PublicBranch branch;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final address = branch.place?.addressText;
    final area = branch.serviceArea;
    final localities = area?.localityNames ?? const <String>[];
    final radiusKm = area?.approxRadiusKm;
    if (branch.isStay && branch.locationType == LocationType.serviceAreaOnly) {
      // Nobody is asked to call where there is no number (BUG-035).
      return switch ((localities.firstOrNull, branch.hasPhone)) {
        (final locality?, true) => Text(strings.stayArea(locality)),
        (final locality?, false) => Text(locality),
        (null, true) => Text(strings.stayCallForAddress),
        (null, false) => const SizedBox.shrink(),
      };
    }
    if (address == null && localities.isEmpty && radiusKm == null) return const SizedBox.shrink();
    final serves = branch.locationType == LocationType.hybrid
        ? strings.profileAlsoServes
        : strings.profileServes;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        if (address != null)
          Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            spacing: 8,
            children: [
              const Icon(Icons.place_outlined, size: 22),
              Expanded(child: Text(address)),
            ],
          ),
        if (localities.isNotEmpty) Text(serves(localities.join(', '))),
        if (radiusKm != null)
          Text(strings.profileApproxRadius(radiusKm), style: Theme.of(context).textTheme.bodySmall),
      ],
    );
  }
}
