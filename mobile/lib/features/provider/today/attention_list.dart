import 'package:material_ui/material_ui.dart';

import '../../../core/browser.dart';
import '../../../core/provider/provider_models.dart';
import '../../../core/provider/web_pages.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../claim/claim_screen.dart';
import 'shop_report_rows.dart';
import 'today_rules.dart';
import 'today_text.dart';

/// SCR-MP-01's "Needs your attention ({count})" (AC-m1.6, AC-m1.7), in the web's order: what
/// customers say is wrong (ST-071) and the rows to fix, then a claim waiting on the caller (all of
/// them in the count), then "Recently ended", which the heading doesn't count (web N6). The claim
/// row opens SCR-MP-03 (m3a). "Add opening hours" and a waiting location are information only; a
/// row that opens the web says so to TalkBack.
class AttentionList extends StatelessWidget {
  const AttentionList({
    super.key,
    required this.business,
    required this.branches,
    required this.reports,
    required this.verification,
    required this.now,
  });

  final MyBusiness business;
  final List<BranchSummary> branches;
  final List<BranchReport> reports;
  final Verification verification;
  final DateTime now;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final languageCode = Localizations.localeOf(context).languageCode;
    final items = attentionOf(branches);
    final claimInfo = switch (verification) {
      NeedsInformation(:final claimId) => claimId,
      _ => null,
    };
    final recentlyEnded = recentlyEndedOf(branches, now);
    final count = reports.length + items.length + (claimInfo == null ? 0 : 1);

    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Semantics(
          header: true,
          child: Text(
            strings.mpTodayAttentionTitle(count),
            style: Theme.of(context).textTheme.titleMedium,
          ),
        ),
        if (count == 0) Text(strings.mpTodayAttentionNone),
        for (final shown in reports)
          ShopReportRow(
            key: ValueKey(shown.report.id),
            businessId: business.id,
            shown: shown,
            now: now,
          ),
        for (final item in items) _itemRow(context, strings, item, languageCode),
        if (claimInfo != null)
          ListTile(
            minTileHeight: 48,
            contentPadding: EdgeInsets.zero,
            leading: const Icon(Icons.mark_email_unread_outlined),
            title: Text(strings.mpTodayAttentionClaimInfo(business.nameIn(languageCode))),
            trailing: const Icon(Icons.chevron_right),
            onTap: () => openClaim(context, claimInfo),
          ),
        if (recentlyEnded.isNotEmpty) ...[
          const SizedBox(height: 8),
          Semantics(
            header: true,
            child: Text(
              strings.mpTodayAttentionRecent,
              style: Theme.of(context).textTheme.titleSmall,
            ),
          ),
          for (final branch in recentlyEnded)
            _InfoRow(
              icon: Icons.schedule,
              text: strings.mpTodayAttentionStatusExpired(
                branch.nameIn(languageCode),
                statusLabel(strings, branch.liveStatus!.status),
                timeAgo(strings, branch.liveStatus!.expiresAt, now),
              ),
            ),
        ],
      ],
    );
  }

  Widget _itemRow(
    BuildContext context,
    AppLocalizations strings,
    AttentionItem item,
    String languageCode,
  ) {
    final name = item.branch.nameIn(languageCode);
    return switch (item) {
      // Publishing is on the web in R0 (design §9.1).
      NotPublishable(:final missingCount) => _WebRow(
        icon: Icons.unpublished_outlined,
        text: strings.mpTodayAttentionNotPublishable(name, missingCount),
        page: ProviderWebPages.business(business.id),
      ),
      LocationWaiting() => _InfoRow(
        icon: Icons.location_searching,
        text: strings.mpTodayAttentionLocationWaiting(name),
      ),
      NoHours() => _InfoRow(icon: Icons.schedule, text: strings.mpTodayAttentionNoHours(name)),
      LocationToConfirm(:final branch) => _WebRow(
        icon: Icons.my_location,
        text: strings.mpTodayAttentionConfirmLocation(name),
        page: ProviderWebPages.branch(business.id, branch.id, BranchSection.location),
      ),
    };
  }
}

/// A row that opens a web page, at least 48 dp tall, read as "{item}. Opens in your browser".
class _WebRow extends StatelessWidget {
  const _WebRow({required this.icon, required this.text, required this.page});

  final IconData icon;
  final String text;
  final Uri page;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Semantics(
      container: true,
      label: strings.mpCommonOpensInBrowser(text),
      excludeSemantics: true,
      button: true,
      child: ListTile(
        minTileHeight: 48,
        contentPadding: EdgeInsets.zero,
        leading: Icon(icon),
        title: Text(text),
        trailing: const Icon(Icons.open_in_new),
        onTap: () => openInBrowser(context, page),
      ),
    );
  }
}

class _InfoRow extends StatelessWidget {
  const _InfoRow({required this.icon, required this.text});

  final IconData icon;
  final String text;

  @override
  Widget build(BuildContext context) => ListTile(
    minTileHeight: 48,
    contentPadding: EdgeInsets.zero,
    leading: Icon(icon),
    title: Text(text),
  );
}

/// ENT-01, UX-INV-09: always shown.
class FreeListingCard extends StatelessWidget {
  const FreeListingCard({super.key});

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Card(
      child: ListTile(
        leading: const Icon(Icons.volunteer_activism_outlined),
        title: Text(strings.mpTodayFreeTitle),
        subtitle: Text(strings.mpTodayFreeBody),
      ),
    );
  }
}
