import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/app_mode.dart';
import '../../l10n/generated/app_localizations.dart';
import '../account/legal_screen.dart';

/// Provider mode (ARC-07.7): branches, offers and stock, live status, reviews.
class ProviderHomeScreen extends ConsumerWidget {
  const ProviderHomeScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final strings = AppLocalizations.of(context);

    return Scaffold(
      appBar: AppBar(
        title: Text(strings.providerMode),
        actions: [
          TextButton(
            onPressed: () => ref.read(appModeProvider.notifier).switchToCustomer(),
            child: Text(strings.customerMode),
          ),
          const LegalButton(),
        ],
      ),
      body: ListView(
        children: [
          ListTile(leading: const Icon(Icons.store), title: Text(strings.myBranches)),
          ListTile(leading: const Icon(Icons.inventory_2), title: Text(strings.offersAndStock)),
          ListTile(leading: const Icon(Icons.bolt), title: Text(strings.liveStatus)),
          ListTile(leading: const Icon(Icons.reviews), title: Text(strings.reviews)),
        ],
      ),
    );
  }
}
