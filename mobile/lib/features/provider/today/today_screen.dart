import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/app_mode.dart';
import '../../../core/browser.dart';
import '../../../core/provider/provider_models.dart';
import '../../../core/provider/web_pages.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../account/account_button.dart';
import '../../account/legal_button.dart';
import '../status/live_status_changes.dart';
import 'today_business_view.dart';
import 'today_providers.dart';

/// SCR-MP-01 Today, provider mode's first screen (ST-054 m1): the chosen business's verification,
/// live status, what needs attention and the free-tier line. Everything else is on the web in R0.
class TodayScreen extends ConsumerWidget {
  const TodayScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final businesses = ref.watch(myBusinessesProvider);
    final chosenId = ref.watch(todaySelectionProvider).businessId;
    final business = chosenOf(businesses.value ?? const [], chosenId);

    return Scaffold(
      appBar: AppBar(
        title: _BusinessSwitcher(businesses: businesses.value ?? const [], business: business),
        actions: [
          const LegalButton(),
          const AccountButton(),
          _OverflowMenu(business: business),
        ],
      ),
      body: switch (businesses) {
        AsyncData(:final value) when value.isEmpty => const _NoBusiness(),
        AsyncData() => TodayBusinessView(business: business!),
        AsyncError(:final error) => _LoadFailed(
          isOffline: error == ApiProblem.network,
          onRetry: () => ref.invalidate(myBusinessesProvider),
        ),
        _ => Center(
          child: Semantics(label: strings.profileLoading, child: const CircularProgressIndicator()),
        ),
      },
    );
  }
}

/// A dropdown when there are several businesses, plain text for one (UX SCR-MP-01).
class _BusinessSwitcher extends ConsumerWidget {
  const _BusinessSwitcher({required this.businesses, required this.business});

  final List<MyBusiness> businesses;
  final MyBusiness? business;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final languageCode = Localizations.localeOf(context).languageCode;
    final chosen = business;
    if (chosen == null) return Text(strings.mpTodayTitle);
    final name = Text(chosen.nameIn(languageCode), overflow: TextOverflow.ellipsis);
    if (businesses.length < 2) return name;
    return TextButton.icon(
      style: TextButton.styleFrom(minimumSize: const Size(48, 48)),
      onPressed: () => chooseBusiness(context, businesses),
      icon: const Icon(Icons.arrow_drop_down),
      iconAlignment: IconAlignment.end,
      label: name,
    );
  }
}

/// The business switcher's sheet: the caller's businesses, by name in the app's language.
Future<void> chooseBusiness(BuildContext context, List<MyBusiness> businesses) async {
  // Taken before the sheet opens: the caller may be gone once it closes.
  final selection = ProviderScope.containerOf(
    context,
    listen: false,
  ).read(todaySelectionProvider.notifier);
  final strings = AppLocalizations.of(context);
  final languageCode = Localizations.localeOf(context).languageCode;
  final chosenId = await showModalBottomSheet<String>(
    context: context,
    builder: (sheetContext) => SafeArea(
      child: ListView(
        shrinkWrap: true,
        children: [
          ListTile(title: Text(strings.mpShellChooseBusiness)),
          for (final business in businesses)
            ListTile(
              minTileHeight: 48,
              title: Text(business.nameIn(languageCode)),
              onTap: () => Navigator.pop(sheetContext, business.id),
            ),
        ],
      ),
    ),
  );
  if (chosenId != null) selection.chooseBusiness(chosenId);
}

enum _OverflowAction { customerMode, openOnWeb }

class _OverflowMenu extends ConsumerWidget {
  const _OverflowMenu({required this.business});

  final MyBusiness? business;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final chosen = business;
    return PopupMenuButton<_OverflowAction>(
      onSelected: (action) => switch (action) {
        _OverflowAction.customerMode => ref.read(appModeProvider.notifier).switchToCustomer(),
        _OverflowAction.openOnWeb => openInBrowser(context, ProviderWebPages.business(chosen!.id)),
      },
      itemBuilder: (_) => [
        PopupMenuItem(value: _OverflowAction.customerMode, child: Text(strings.customerMode)),
        if (chosen != null)
          PopupMenuItem(value: _OverflowAction.openOnWeb, child: Text(strings.mpCommonOpenOnWeb)),
      ],
    );
  }
}

/// No business, draft or open claim any more (UX SCR-MP-01 "No business"); reached when the last
/// one goes while provider mode is open, before `/me` drops the mode.
class _NoBusiness extends ConsumerWidget {
  const _NoBusiness();

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(24),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Text(strings.mpTodayNoBusinessBody(strings.appName), textAlign: TextAlign.center),
            const SizedBox(height: 16),
            FilledButton(
              onPressed: () => openInBrowser(context, ProviderWebPages.onboarding()),
              child: Text(strings.mpTodayNoBusiness),
            ),
            TextButton(
              onPressed: () => ref.read(appModeProvider.notifier).switchToCustomer(),
              child: Text(strings.mpTodayBackToCustomer),
            ),
          ],
        ),
      ),
    );
  }
}

/// The businesses couldn't be read. Offline, it says so, and how many status changes wait to be
/// sent: no branch list is kept, so the control can't be offered (UX Q6).
class _LoadFailed extends ConsumerWidget {
  const _LoadFailed({required this.isOffline, required this.onRetry});

  final bool isOffline;
  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final waitingCount = ref.watch(
      liveStatusChangesProvider.select(
        (all) => all.values.where((changes) => changes.waiting != null).length,
      ),
    );
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(24),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Text(
              isOffline ? strings.mpTodayOfflineEmpty : strings.mpCommonLoadFailed,
              textAlign: TextAlign.center,
            ),
            if (isOffline && waitingCount > 0)
              Text(strings.mpTodayWaitingCount(waitingCount), textAlign: TextAlign.center),
            TextButton(onPressed: onRetry, child: Text(strings.tryAgain)),
          ],
        ),
      ),
    );
  }
}
