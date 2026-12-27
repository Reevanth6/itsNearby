import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/notice_text.dart';
import '../../../l10n/generated/app_localizations.dart';

/// A page that couldn't be read (UX-ST-03): with no connection it says so, which isn't "couldn't
/// load" (ST-066 design §5, INV-06): no old price stands in for a current one.
class PageProblem extends StatelessWidget {
  const PageProblem({super.key, required this.error, required this.failure, required this.onRetry});

  final Object error;

  /// What to say when it isn't the connection.
  final String failure;
  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Center(
      child: SingleChildScrollView(
        padding: const EdgeInsets.all(24),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          spacing: 12,
          children: [
            NoticeText(switch (error) {
              ApiProblem(:final code) when code == ApiProblem.network.code =>
                strings.resultsOffline,
              _ => failure,
            }),
            FilledButton(onPressed: onRetry, child: Text(strings.tryAgain)),
          ],
        ),
      ),
    );
  }
}

/// UX-ST-01: grey blocks where a page's parts will be, read out once.
class PageSkeleton extends StatelessWidget {
  const PageSkeleton({super.key});

  static const _heights = [32.0, 20.0, 96.0, 160.0];

  @override
  Widget build(BuildContext context) => Semantics(
    label: AppLocalizations.of(context).profileLoading,
    liveRegion: true,
    child: ExcludeSemantics(
      child: SingleChildScrollView(
        padding: const EdgeInsets.all(16),
        child: Column(
          spacing: 12,
          children: [
            for (final height in _heights)
              Container(
                height: height,
                decoration: BoxDecoration(
                  color: Theme.of(context).colorScheme.surfaceContainerHighest,
                  borderRadius: BorderRadius.circular(12),
                ),
              ),
          ],
        ),
      ),
    ),
  );
}
