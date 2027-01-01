import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../today/today_text.dart';

/// A provider screen's read that failed (the schedule, a claim): why, announced (UX N6), and Try
/// again.
class LoadFailed extends StatelessWidget {
  const LoadFailed({super.key, required this.problem, required this.onRetry, this.noAccessText});

  final Object? problem;
  final VoidCallback onRetry;

  /// Overrides the 403 or 404 line on a screen that doesn't show a branch (the claim).
  final String? noAccessText;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final problem = this.problem;
    return Center(
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          Semantics(
            container: true,
            liveRegion: true,
            child: Text(
              problem is ApiProblem && isNoAccess(problem)
                  ? noAccessText ?? strings.mpCommonNoAccess
                  : strings.mpCommonLoadFailed,
            ),
          ),
          TextButton(onPressed: onRetry, child: Text(strings.tryAgain)),
        ],
      ),
    );
  }
}
