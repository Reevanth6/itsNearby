import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/api_reach.dart';
import '../../../core/faults/fault_words.dart';
import '../../../core/look/info_card.dart';
import '../../../core/provider/provider_models.dart';
import '../../../core/provider/shop_report.dart';
import '../../../core/provider/web_pages.dart';
import '../../../core/session.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../hours/hours_screen.dart';
import '../special/special_days_screen.dart';
import '../status/status_panels.dart';
import 'attention_list.dart';
import 'live_status_control.dart';
import 'rebuild_at.dart';
import 'today_heading.dart';
import 'today_providers.dart';
import 'today_rules.dart';
import 'today_screen.dart';
import 'today_text.dart';
import 'verification_card.dart';

/// Today's body for one business, as the owner approved it (ST-097, DEC-125): who it is, what needs
/// an answer, its verification while that is open, the live status, the hours, and the web.
class TodayBusinessView extends ConsumerWidget {
  const TodayBusinessView({super.key, required this.business, required this.businesses});

  final MyBusiness business;

  /// Every business of the caller's, for the switcher.
  final List<MyBusiness> businesses;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    if (business.isCatalogEditorOnly) return _CatalogEditorView(business, businesses);
    final languageCode = Localizations.localeOf(context).languageCode;
    final claims = ref.watch(myClaimsProvider).value ?? const [];
    final verification = verificationOf(business, claimOn(business, claims));
    final branches = ref.watch(
      branchesProvider((businessId: business.id, languageCode: languageCode)),
    );
    // A list that can't be read again says so, and nothing is shown from before.
    final loaded = switch (branches) {
      AsyncData(:final value) => value,
      _ => null,
    };
    // Only an answer as it was read: until then, or when it can't be, nothing is said of them.
    final reports = switch (ref.watch(shopReportsProvider(business.id))) {
      AsyncData(:final value) => value,
      _ => const <ShopReport>[],
    };
    final attention = TodayAttention.of(loaded ?? const [], reports, verification);
    final branch = chosenBranchOf(loaded ?? const [], ref.watch(todaySelectionProvider).branchId);
    return RebuildAt(
      // The server's clock as last measured, so a phone set wrong doesn't end a status early or
      // late (UX N3).
      clock: ref.watch(serverClockProvider),
      nextOf: (now) => nextEndOf(loaded ?? const [], now),
      builder: (context, now) => ListView(
        padding: const EdgeInsets.all(16),
        children: [
          const OfflineBanner(),
          TodayHeading(business: business, businesses: businesses),
          if (branch != null) BranchSwitcher(branches: loaded!, branch: branch),
          if (attention.count > 0)
            AttentionCard(business: business, attention: attention, now: now),
          VerificationCard(
            businessId: business.id,
            verification: verification,
            isNotFindable: isNotFindable(business, verification, loaded),
          ),
          if (isPrivateUntilVerified(business)) const _PrivateCard(),
          if (loaded == null)
            _BranchesPending(branches)
          else ...[
            if (branch == null && _isManagerOnly) const _NoBranches(),
            if (branch != null && maySetLiveStatus(business)) ...[
              LiveStatusControl(
                key: ValueKey(branch.id),
                business: business,
                branch: branch,
                now: now,
                onNoAccess: () => _onNoAccess(context),
              ),
              _HoursRows(business: business, branch: branch),
            ],
            QuietCard(branches: loaded, hasAttention: attention.count > 0, now: now),
          ],
          WebRowsCard(business: business),
          const FreeListingCard(),
        ],
      ),
    );
  }

  bool get _isManagerOnly =>
      !business.isOwner && business.roles.contains(BusinessRole.branchManager);

  /// AC-m1.8: the branch went, or the caller's role on it did. Say so, read who the caller is
  /// again (AC-m1.9: a role that went drops provider mode), and reopen the switcher.
  Future<void> _onNoAccess(BuildContext context) async {
    // The container, not this widget's ref: the widget may be rebuilt away while the reads run.
    final container = ProviderScope.containerOf(context, listen: false);
    final strings = AppLocalizations.of(context);
    ScaffoldMessenger.of(context).showSnackBar(SnackBar(content: Text(strings.mpCommonNoAccess)));
    container.read(todaySelectionProvider.notifier).forgetBranch();
    await _reloadAccess(container);
    final businesses = await container.read(myBusinessesProvider.future);
    if (context.mounted && businesses.length > 1) await chooseBusiness(context, businesses);
  }
}

/// A catalog editor manages nothing here yet (UX: no dead controls).
class _CatalogEditorView extends StatelessWidget {
  const _CatalogEditorView(this.business, this.businesses);

  final MyBusiness business;
  final List<MyBusiness> businesses;

  @override
  Widget build(BuildContext context) => ListView(
    padding: const EdgeInsets.all(16),
    children: [
      const OfflineBanner(),
      TodayHeading(business: business, businesses: businesses),
      InfoCard(children: [Text(AppLocalizations.of(context).mpTodayCatalogEditor)]),
      WebRowsCard(business: business),
      const FreeListingCard(),
    ],
  );
}

/// The branches are being read, or couldn't be.
class _BranchesPending extends StatelessWidget {
  const _BranchesPending(this.branches);

  final AsyncValue<List<BranchSummary>> branches;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return switch (branches) {
      AsyncError(:final error) => InfoCard(
        children: [
          Text(
            error is ApiProblem && isNoAccess(error)
                ? strings.mpCommonNoAccess
                : strings.mpCommonLoadFailed,
          ),
          TextButton(
            onPressed: () => _reloadAccess(ProviderScope.containerOf(context, listen: false)),
            child: Text(strings.tryAgain),
          ),
        ],
      ),
      _ => const Padding(
        padding: EdgeInsets.all(16),
        child: Center(child: CircularProgressIndicator()),
      ),
    };
  }
}

/// Reads the caller's roles (the session's `/me` flags) and businesses again.
Future<void> _reloadAccess(ProviderContainer container) async {
  container
    ..invalidate(myBusinessesProvider)
    ..invalidate(branchesProvider)
    ..invalidate(myClaimsProvider)
    ..invalidate(shopReportsProvider);
  try {
    await container.read(sessionProvider.notifier).refresh();
  } on ApiProblem {
    // Unreachable now: the flags stay as they were and the next start or read checks them again.
  }
}

/// 02 PROV-02 (AC-m1.5): told, not warned of.
class _PrivateCard extends StatelessWidget {
  const _PrivateCard();

  @override
  Widget build(BuildContext context) => RowsCard(
    rows: [
      ListTile(
        leading: const Icon(Icons.lock_outline),
        title: Text(AppLocalizations.of(context).mpTodayPrivateUntilVerified),
      ),
    ],
  );
}

class _NoBranches extends StatelessWidget {
  const _NoBranches();

  @override
  Widget build(BuildContext context) =>
      InfoCard(children: [Text(AppLocalizations.of(context).mpTodayManagerNoBranches)]);
}

/// The way to a branch's hours (ST-054 m2b): the people who may set a status may edit them (ST-053
/// slice a1).
class _HoursRows extends StatelessWidget {
  const _HoursRows({required this.business, required this.branch});

  final MyBusiness business;
  final BranchSummary branch;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    Widget row(IconData icon, String title, Route<void> Function() page) => ListTile(
      minTileHeight: 56,
      leading: Icon(icon),
      title: Text(title, style: Theme.of(context).textTheme.labelLarge),
      trailing: const Icon(Icons.chevron_right),
      onTap: () => Navigator.of(context).push(page()),
    );
    return RowsCard(
      rows: [
        row(
          Icons.schedule,
          strings.hoursTitle,
          () => MaterialPageRoute<void>(
            settings: const RouteSettings(name: AppScreens.hours),
            builder: (_) => HoursScreen(business: business, branch: branch),
          ),
        ),
        row(
          Icons.calendar_today_outlined,
          strings.hoursSpecial,
          () => MaterialPageRoute<void>(
            settings: const RouteSettings(name: AppScreens.specialDays),
            builder: (_) => SpecialDaysScreen(business: business, branch: branch),
          ),
        ),
      ],
    );
  }
}

/// What is done on the website in R0.
class WebRowsCard extends StatelessWidget {
  const WebRowsCard({super.key, required this.business});

  final MyBusiness business;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return RowsCard(
      rows: [
        if (business.isOwner)
          WebRow(
            icon: Icons.storefront_outlined,
            text: strings.mpTodayCloseBusiness,
            page: ProviderWebPages.businessProfile(business.id),
          ),
        WebRow(
          icon: Icons.language,
          text: strings.mpCommonOpenOnWeb,
          page: ProviderWebPages.business(business.id),
        ),
      ],
    );
  }
}
