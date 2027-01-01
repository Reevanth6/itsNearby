import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/api_reach.dart';
import '../../../core/browser.dart';
import '../../../core/faults/fault_words.dart';
import '../../../core/look/state_label.dart';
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
import 'shop_report_rows.dart';
import 'today_providers.dart';
import 'today_rules.dart';
import 'today_screen.dart';
import 'today_text.dart';
import 'verification_card.dart';

/// Today's body for one business, in the order of the UX spec: role, branch, verification, the
/// private-until-verified banner, live status, what needs attention, and the free-tier card.
class TodayBusinessView extends ConsumerWidget {
  const TodayBusinessView({super.key, required this.business});

  final MyBusiness business;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final languageCode = Localizations.localeOf(context).languageCode;
    final claims = ref.watch(myClaimsProvider).value ?? const [];
    final verification = verificationOf(business, claimOn(business, claims));
    final branches = ref.watch(
      branchesProvider((businessId: business.id, languageCode: languageCode)),
    );

    return ListView(
      padding: const EdgeInsets.all(16),
      children: [
        const OfflineBanner(),
        _RoleChip(role: business.mainRole),
        const SizedBox(height: 8),
        if (business.isCatalogEditorOnly)
          Text(strings.mpTodayCatalogEditor)
        else ...[
          VerificationCard(
            businessId: business.id,
            verification: verification,
            isNotFindable: isNotFindable(business, verification, branches.value),
          ),
          if (isPrivateUntilVerified(business)) const _PrivateBanner(),
          _BranchPart(business: business, branches: branches, verification: verification),
          if (business.isOwner)
            ListTile(
              minTileHeight: 48,
              contentPadding: EdgeInsets.zero,
              leading: const Icon(Icons.storefront_outlined),
              title: Text(strings.mpTodayCloseBusiness),
              trailing: const Icon(Icons.open_in_new),
              onTap: () => openInBrowser(context, ProviderWebPages.businessProfile(business.id)),
            ),
        ],
        const FreeListingCard(),
      ],
    );
  }
}

class _BranchPart extends ConsumerWidget {
  const _BranchPart({required this.business, required this.branches, required this.verification});

  final MyBusiness business;
  final AsyncValue<List<BranchSummary>> branches;
  final Verification verification;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    return switch (branches) {
      AsyncData(:final value) => RebuildAt(
        // The server's clock as last measured, so a phone set wrong doesn't end a status early or
        // late (UX N3).
        clock: ref.watch(serverClockProvider),
        nextOf: (now) => nextEndOf(value, now),
        builder: (context, now) => _withBranches(context, ref, value, now),
      ),
      AsyncError(:final error) => Column(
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

  Widget _withBranches(
    BuildContext context,
    WidgetRef ref,
    List<BranchSummary> value,
    DateTime now,
  ) {
    final strings = AppLocalizations.of(context);
    final branch = chosenBranchOf(value, ref.watch(todaySelectionProvider).branchId);
    final isManager = !business.isOwner && business.roles.contains(BusinessRole.branchManager);
    // Only an answer as it was read: until then, or when it can't be, nothing is said of them.
    final reports = switch (ref.watch(shopReportsProvider(business.id))) {
      AsyncData(:final value) => value,
      _ => const <ShopReport>[],
    };
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        if (branch == null && isManager) Text(strings.mpTodayManagerNoBranches),
        if (branch != null) ...[
          _BranchSwitcher(branches: value, branch: branch),
          if (maySetLiveStatus(business)) ...[
            LiveStatusControl(
              business: business,
              branch: branch,
              now: now,
              onNoAccess: () => _onNoAccess(context),
            ),
            // ST-054 m2b: the people who may set a status may edit the hours (ST-053 slice a1).
            ListTile(
              minTileHeight: 48,
              contentPadding: EdgeInsets.zero,
              leading: const Icon(Icons.schedule),
              title: Text(strings.hoursTitle),
              trailing: const Icon(Icons.chevron_right),
              onTap: () => Navigator.of(context).push(
                MaterialPageRoute<void>(
                  settings: const RouteSettings(name: AppScreens.hours),
                  builder: (_) => HoursScreen(branch: branch),
                ),
              ),
            ),
            ListTile(
              minTileHeight: 48,
              contentPadding: EdgeInsets.zero,
              leading: const Icon(Icons.event_busy),
              title: Text(strings.hoursSpecial),
              trailing: const Icon(Icons.chevron_right),
              onTap: () => Navigator.of(context).push(
                MaterialPageRoute<void>(
                  settings: const RouteSettings(name: AppScreens.specialDays),
                  builder: (_) => SpecialDaysScreen(branch: branch),
                ),
              ),
            ),
          ],
        ],
        const SizedBox(height: 8),
        AttentionList(
          business: business,
          branches: value,
          reports: branchReportsOf(reports, value),
          verification: verification,
          now: now,
        ),
      ],
    );
  }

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

/// "Your role: Branch manager", with text and an icon (UX SCR-MP-01).
class _RoleChip extends StatelessWidget {
  const _RoleChip({required this.role});

  final BusinessRole? role;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Align(
      alignment: AlignmentDirectional.centerStart,
      child: StateLabel(
        strings.mpShellRole(roleLabel(strings, role)),
        tone: LabelTone.plain,
        icon: Icons.badge_outlined,
      ),
    );
  }
}

/// 02 PROV-02 (AC-m1.5): info-styled, not an error.
class _PrivateBanner extends StatelessWidget {
  const _PrivateBanner();

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Card(
      color: Theme.of(context).colorScheme.secondaryContainer,
      child: ListTile(
        leading: const Icon(Icons.lock_outline),
        title: Text(strings.mpTodayPrivateUntilVerified),
      ),
    );
  }
}

/// Only the branches API-40.6b returns (AC-m1.3); read as "Branch: {name}, {locality}. Change
/// branch." A single branch is shown without the sheet.
class _BranchSwitcher extends ConsumerWidget {
  const _BranchSwitcher({required this.branches, required this.branch});

  final List<BranchSummary> branches;
  final BranchSummary branch;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final languageCode = Localizations.localeOf(context).languageCode;
    final name = branch.nameIn(languageCode);
    final locality = branch.localityName;
    final canChange = branches.length > 1;
    // A node of its own, so the label isn't joined to the rows below it.
    return Semantics(
      container: true,
      label: switch ((canChange, locality)) {
        (false, _) => null,
        (true, null) => strings.mpShellBranchNoLocality(name),
        (true, final locality?) => strings.mpShellBranch(name, locality),
      },
      excludeSemantics: canChange,
      button: canChange,
      child: ListTile(
        minTileHeight: 48,
        contentPadding: EdgeInsets.zero,
        leading: const Icon(Icons.store_outlined),
        title: Text(name),
        subtitle: locality == null ? null : Text(locality),
        trailing: canChange ? const Icon(Icons.arrow_drop_down) : null,
        onTap: canChange ? () => _choose(context, ref, languageCode) : null,
      ),
    );
  }

  Future<void> _choose(BuildContext context, WidgetRef ref, String languageCode) async {
    // Taken before the sheet opens: this widget may be gone once it closes.
    final selection = ref.read(todaySelectionProvider.notifier);
    final chosenId = await showModalBottomSheet<String>(
      context: context,
      builder: (sheetContext) => SafeArea(
        child: ListView(
          shrinkWrap: true,
          children: [
            for (final option in branches)
              ListTile(
                minTileHeight: 48,
                title: Text(option.nameIn(languageCode)),
                subtitle: option.localityName == null ? null : Text(option.localityName!),
                onTap: () => Navigator.pop(sheetContext, option.id),
              ),
          ],
        ),
      ),
    );
    if (chosenId != null) selection.chooseBranch(chosenId);
  }
}
