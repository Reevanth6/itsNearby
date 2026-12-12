import 'package:material_ui/material_ui.dart';

import '../../../core/notice_text.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'results_controller.dart';

const _secondsPerMinute = 60;

/// Why the list can't go on, with Try again (UX-ST-03, -07): busy (a 503, never "no results"),
/// too many searches with a countdown, offline, or failed with the request's reference. Shown in
/// place of the list, or under its cards when a next page failed.
class ResultsProblem extends StatelessWidget {
  const ResultsProblem({super.key, required this.state, required this.onRetry});

  final ResultsState state;
  final VoidCallback onRetry;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final correlationId = state.correlationId;
    return Padding(
      padding: const EdgeInsets.all(16),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          NoticeText(_message(strings)),
          if (state.status == ResultsStatus.failed && correlationId != null)
            SelectableText(
              strings.resultsReference(correlationId),
              style: Theme.of(context).textTheme.bodySmall,
            ),
          const SizedBox(height: 8),
          FilledButton(onPressed: state.canRetry ? onRetry : null, child: Text(strings.tryAgain)),
        ],
      ),
    );
  }

  String _message(AppLocalizations strings) => switch (state.status) {
    ResultsStatus.busy => state.canRetry ? strings.resultsBusyOver : strings.resultsBusy,
    ResultsStatus.rateLimited =>
      state.canRetry
          ? strings.resultsRateLimitOver
          : strings.resultsRateLimited(_minutesAndSeconds(state.secondsUntilRetry ?? 0)),
    ResultsStatus.offline => strings.resultsOffline,
    // A slow request, the only other one with Try again while waiting.
    ResultsStatus.loading || ResultsStatus.loadingMore => strings.resultsSlow,
    _ => strings.resultsFailed,
  };
}

/// "1:05": a countdown as minutes and seconds (UX-ST-07).
String _minutesAndSeconds(int seconds) {
  final minutes = seconds ~/ _secondsPerMinute;
  final rest = seconds % _secondsPerMinute;
  return '$minutes:${rest.toString().padLeft(2, '0')}';
}
