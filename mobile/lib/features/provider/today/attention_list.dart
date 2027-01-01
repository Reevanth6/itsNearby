import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/browser.dart';
import '../../../core/look/info_card.dart';
import '../../../core/look/main_or_second_button.dart';
import '../../../core/provider/provider_models.dart';
import '../../../core/provider/shop_report.dart';
import '../../../core/provider/web_pages.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../claim/claim_screen.dart';
import '../claim/claim_text.dart';
import 'shop_report_rows.dart';
import 'today_providers.dart';
import 'today_rules.dart';
import 'today_text.dart';

/// What waits on the caller, in the web's order: what customers say is wrong (ST-071), the rows to
/// fix, then a claim the team asked about.
class TodayAttention {
  const TodayAttention({required this.reports, required this.items, required this.claimId});

  factory TodayAttention.of(
    List<BranchSummary> branches,
    List<ShopReport> reports,
    Verification verification,
  ) => TodayAttention(
    reports: branchReportsOf(reports, branches),
    items: attentionOf(branches),
    claimId: switch (verification) {
      NeedsInformation(:final claimId) => claimId,
      _ => null,
    },
  );

  final List<BranchReport> reports;
  final List<AttentionItem> items;

  /// The caller's claim that waits on their answer.
  final String? claimId;

  int get count => reports.length + items.length + (claimId == null ? 0 : 1);
}

/// SCR-MP-01's "Needs your attention ({count})" (AC-m1.6, AC-m1.7), above everything else and on
/// amber's tint (ST-097, UX-57); only there when something does. "Add opening hours" and a waiting
/// location are information only; a row that opens the web says so to TalkBack.
class AttentionCard extends StatelessWidget {
  const AttentionCard({
    super.key,
    required this.business,
    required this.attention,
    required this.now,
  });

  final MyBusiness business;
  final TodayAttention attention;
  final DateTime now;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final languageCode = Localizations.localeOf(context).languageCode;
    final TodayAttention(:reports, :items, :claimId, :count) = attention;
    return InfoCard(
      title: strings.mpTodayAttentionTitle(count),
      tint: CardTint.attention,
      children: [
        for (final (index, shown) in reports.indexed)
          ShopReportRow(
            key: ValueKey(shown.report.id),
            business: business,
            shown: shown,
            now: now,
            // A page has one amber button: what comes first.
            isFirst: index == 0,
          ),
        for (final item in items) _itemRow(context, strings, item, languageCode),
        if (claimId != null) _ClaimRow(claimId: claimId, isFirst: reports.isEmpty),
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
      NotPublishable(:final missingCount) => WebRow(
        icon: Icons.unpublished_outlined,
        text: strings.mpTodayAttentionNotPublishable(name, missingCount),
        padding: EdgeInsets.zero,
        page: ProviderWebPages.business(business.id),
      ),
      LocationWaiting() => _InfoRow(
        icon: Icons.location_searching,
        text: strings.mpTodayAttentionLocationWaiting(name),
      ),
      NoHours() => _InfoRow(icon: Icons.schedule, text: strings.mpTodayAttentionNoHours(name)),
      LocationToConfirm(:final branch) => WebRow(
        icon: Icons.my_location,
        text: strings.mpTodayAttentionConfirmLocation(name),
        padding: EdgeInsets.zero,
        page: ProviderWebPages.branch(business.id, branch.id, BranchSection.location),
      ),
    };
  }
}

/// "Our team needs more information for your claim. Reply by {date}." The date follows once the
/// claim is read, and its absence holds nothing up.
class _ClaimRow extends ConsumerWidget {
  const _ClaimRow({required this.claimId, required this.isFirst});

  final String claimId;
  final bool isFirst;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final respondBy = ref.watch(claimDeadlineProvider(claimId)).value;
    return Column(
      crossAxisAlignment: CrossAxisAlignment.stretch,
      spacing: 12,
      children: [
        Text(
          [
            strings.mpTodayAttentionClaim,
            if (respondBy != null) strings.mpClaimReplyBy(claimDateText(strings, respondBy)),
          ].join(' '),
        ),
        MainOrSecondButton(
          isMain: isFirst,
          onPressed: () => openClaim(context, claimId),
          child: Text(strings.mpTodayReply),
        ),
      ],
    );
  }
}

/// "Nothing needs your attention." where nothing does, and the statuses that ended in the last day,
/// which the other card doesn't count (web N6). Nothing at all when neither is so.
class QuietCard extends StatelessWidget {
  const QuietCard({
    super.key,
    required this.branches,
    required this.hasAttention,
    required this.now,
  });

  final List<BranchSummary> branches;
  final bool hasAttention;
  final DateTime now;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final languageCode = Localizations.localeOf(context).languageCode;
    final recentlyEnded = recentlyEndedOf(branches, now);
    if (hasAttention && recentlyEnded.isEmpty) return const SizedBox.shrink();
    return InfoCard(
      children: [
        if (!hasAttention) Text(strings.mpTodayAttentionNone),
        if (recentlyEnded.isNotEmpty)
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
    );
  }
}

/// A row that opens a web page, at least 48 dp tall, read as "{item}. Opens in your browser".
class WebRow extends StatelessWidget {
  const WebRow({
    super.key,
    required this.icon,
    required this.text,
    required this.page,
    this.padding,
  });

  final IconData icon;
  final String text;
  final Uri page;
  final EdgeInsets? padding;

  @override
  Widget build(BuildContext context) {
    void open() => openInBrowser(context, page);
    return Semantics(
      container: true,
      label: AppLocalizations.of(context).mpCommonOpensInBrowser(text),
      onTap: open,
      excludeSemantics: true,
      button: true,
      child: ListTile(
        minTileHeight: 56,
        contentPadding: padding,
        leading: Icon(icon),
        title: Text(text, style: Theme.of(context).textTheme.labelLarge),
        trailing: const Icon(Icons.open_in_new),
        onTap: open,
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
  Widget build(BuildContext context) => InfoCard(
    tint: CardTint.attention,
    children: [
      Text(
        AppLocalizations.of(context).mpTodayFreeTitle,
        style: Theme.of(context).textTheme.labelLarge,
      ),
    ],
  );
}
