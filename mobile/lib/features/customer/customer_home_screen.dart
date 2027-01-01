import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/api_client.dart';
import '../../core/look/brand_bar.dart';
import '../../core/search/nearby.dart';
import '../../core/session.dart';
import '../../l10n/generated/app_localizations.dart';
import '../account/account_button.dart';
import '../account/legal_button.dart';
import 'category_shortcuts.dart';
import 'location/location_chip.dart';
import 'nearby_section.dart';
import 'search/recent_searches_section.dart';
import 'search/search_box_button.dart';

/// SCR-MC-03 unified home (D009): search first, with the area under it, the recent searches
/// (ENG-02), the verified businesses nearby (ENG-01), then the cluster shortcuts with "All
/// categories" last (DEC-011). Its title is for guests: who signed in knows the app (ST-097).
class CustomerHomeScreen extends ConsumerWidget {
  const CustomerHomeScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final isGuest = switch (ref.watch(sessionProvider)) {
      GuestSession() || ConsentsMissingSession() => true,
      UnknownSession() || SignedInSession() => false,
    };
    return Scaffold(
      // The mode switch is in the account menu (SCR-MC-15, AC-m1.1, AC-m1.2).
      appBar: const BrandBar(actions: [AccountButton()]),
      body: RefreshIndicator(
        onRefresh: () {
          ref.invalidate(nearbyProvider);
          return ref.refresh(clustersProvider(shortcutsIn(context)).future);
        },
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            if (isGuest) const _GuestTitle(),
            const SearchBoxButton(hasSearchEnd: true),
            const SizedBox(height: 4),
            // SCR-MC-03: where searches start from, with the search bar (ST-024).
            const LocationChip(),
            const RecentSearchesSection(),
            const NearbySection(),
            const CategoryShortcuts(),
            const SizedBox(height: 16),
            const Center(child: LegalLink()),
          ],
        ),
      ),
    );
  }
}

class _GuestTitle extends StatelessWidget {
  const _GuestTitle();

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.only(bottom: 14),
    child: Semantics(
      header: true,
      child: Text(
        AppLocalizations.of(context).homeTitle,
        style: Theme.of(context).textTheme.headlineSmall,
      ),
    ),
  );
}
