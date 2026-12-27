import 'package:material_ui/material_ui.dart';

import '../../../core/look/brand_bar.dart';
import '../../../l10n/generated/app_localizations.dart';

/// For a saved route that names no page (another app version's state): it looks and works as a page
/// that isn't public any more, without asking the API (architect, fb9d56e).
class NotAvailableScreen extends StatelessWidget {
  const NotAvailableScreen({super.key});

  @override
  Widget build(BuildContext context) => const Scaffold(
    appBar: BrandBar(),
    body: SafeArea(child: NotAvailable()),
  );
}

/// A business that isn't public any more, or never was.
class NotAvailable extends StatelessWidget {
  const NotAvailable({super.key});

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Center(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Semantics(
              header: true,
              child: Text(
                strings.profileNotAvailableTitle,
                style: Theme.of(context).textTheme.titleMedium,
                textAlign: TextAlign.center,
              ),
            ),
            const SizedBox(height: 8),
            FilledButton(
              onPressed: () => Navigator.of(context).maybePop(),
              child: Text(strings.profileBack),
            ),
          ],
        ),
      ),
    );
  }
}
