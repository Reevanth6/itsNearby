import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/app_mode.dart';
import '../../../core/browser.dart';
import '../../../core/look/brand_bar.dart';
import '../../../core/provider/provider_models.dart';
import '../../../core/provider/web_pages.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../account/account_button.dart';
import '../status/live_status_changes.dart';
import 'today_business_view.dart';
import 'today_providers.dart';

/// SCR-MP-01 Today, provider mode's first screen (ST-054 m1; ST-097, UX-57): the chosen business,
/// what needs attention, its live status and its hours. Everything else is on the web in R0.
class TodayScreen extends ConsumerWidget {
  const TodayScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);
    final businesses = ref.watch(myBusinessesProvider);
    return Scaffold(
      appBar: const BrandBar(actions: [AccountButton()]),
      body: switch (businesses) {
        AsyncData(:final value) when value.isEmpty => const _NoBusiness(),
        AsyncData(:final value) => TodayBusinessView(
          business: chosenOf(value, ref.watch(todaySelectionProvider).businessId)!,
          businesses: value,
        ),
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
            PageTitle(strings.mpTodayTitle),
            const SizedBox(height: 8),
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
