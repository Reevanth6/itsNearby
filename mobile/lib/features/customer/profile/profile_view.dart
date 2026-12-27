import 'package:material_ui/material_ui.dart';

import '../../../core/look/brand_bar.dart';
import '../../../core/look/state_label.dart';
import '../../../core/profile/public_branch.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../report/report_screen.dart';
import 'hours_text.dart';
import 'profile_hours_section.dart';

/// SCR-MC-07's body (design ST-043 §3): the header, the closed and unmanaged banners, open now and
/// the live status, the description, where the business is, and its hours. No map (ADR-13), no
/// distance (the API sends none), and nothing about a plan or payment (D010).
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
        _ClosedBanner(status: branch.operationalStatus),
        if (branch.isUnmanaged) _Notice(text: strings.profileUnmanagedNotice(strings.appName)),
        const SizedBox(height: 8),
        Semantics(
          liveRegion: true,
          child: Text(openNowText(strings, localeName, branch.hours, now)),
        ),
        // V2-LIF-03.1: an unmanaged listing shows no live status, whatever the API sends.
        if (!branch.isUnmanaged && branch.liveStatus != null)
          Text(_liveText(strings, branch.liveStatus!)),
        if (description != null)
          Padding(padding: const EdgeInsets.only(top: 12), child: Text(description)),
        _Location(branch: branch),
        ProfileHoursSection(hours: branch.hours),
        const SizedBox(height: 12),
        _ReportLink(branch: branch),
      ],
    );
  }

  /// PROV-06.1: an expired status is never shown as the status it was.
  String _liveText(AppLocalizations strings, LiveStatus live) {
    if (!live.isCurrent || !now.isBefore(live.expiresAt)) return strings.trustNotRecentlyConfirmed;
    return switch (live.status) {
      LiveStatusValue.available => strings.liveAvailable,
      LiveStatusValue.busy => strings.liveBusy,
      LiveStatusValue.unavailable => strings.liveUnavailable,
    };
  }
}

/// "Report wrong info", quietly at the end of the page (ST-071, DEC-093).
class _ReportLink extends StatelessWidget {
  const _ReportLink({required this.branch});

  final PublicBranch branch;

  @override
  Widget build(BuildContext context) => Align(
    alignment: AlignmentDirectional.centerStart,
    child: TextButton.icon(
      style: TextButton.styleFrom(minimumSize: const Size(48, 48)),
      onPressed: () =>
          Navigator.of(context)
              .push(MaterialPageRoute<void>(builder: (_) => ReportScreen(branch: branch))),
      icon: const Icon(Icons.flag_outlined),
      label: Text(AppLocalizations.of(context).reportLink),
    ),
  );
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

/// DEC-034: a closed business says so in words, never by colour alone.
class _ClosedBanner extends StatelessWidget {
  const _ClosedBanner({required this.status});

  final OperationalStatus status;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return switch (status) {
      OperationalStatus.operational => const SizedBox.shrink(),
      OperationalStatus.temporarilyClosed => _Notice(
        text: strings.profileTemporarilyClosed,
        isStrong: true,
      ),
      OperationalStatus.permanentlyClosed => _Notice(
        text: strings.profilePermanentlyClosed,
        body: strings.profilePermanentlyClosedBody,
        isStrong: true,
      ),
    };
  }
}

class _Notice extends StatelessWidget {
  const _Notice({required this.text, this.body, this.isStrong = false});

  final String text;
  final String? body;
  final bool isStrong;

  @override
  Widget build(BuildContext context) => Card(
    margin: const EdgeInsets.only(top: 12),
    color: Theme.of(context).colorScheme.surfaceContainerHighest,
    child: Padding(
      padding: const EdgeInsets.all(12),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(text, style: isStrong ? const TextStyle(fontWeight: FontWeight.bold) : null),
          if (body case final body?) Text(body),
        ],
      ),
    ),
  );
}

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
      return Padding(
        padding: const EdgeInsets.only(top: 12),
        child: Text(
          localities.isEmpty ? strings.stayCallForAddress : strings.stayArea(localities.first),
        ),
      );
    }
    if (address == null && localities.isEmpty && radiusKm == null) return const SizedBox.shrink();
    final serves = branch.locationType == LocationType.hybrid
        ? strings.profileAlsoServes
        : strings.profileServes;
    return Padding(
      padding: const EdgeInsets.only(top: 12),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          if (address != null) Text(address),
          if (localities.isNotEmpty) Text(serves(localities.join(', '))),
          if (radiusKm != null)
            Text(
              strings.profileApproxRadius(radiusKm),
              style: Theme.of(context).textTheme.bodySmall,
            ),
        ],
      ),
    );
  }
}
