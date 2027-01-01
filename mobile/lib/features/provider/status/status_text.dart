import 'dart:math';

import '../../../core/api_problem.dart';
import '../../../core/provider/live_status_queue.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../customer/profile/hours_text.dart' show inIndia;
import '../today/today_text.dart';
import 'live_status_change_state.dart';
import 'status_length.dart';

// The words of the live-status lines (ST-054 m2, UX SCR-MP-04, B2 and M5).

const _unprocessableStatus = 422;
const _tooManyRequestsStatus = 429;

/// "6:30 PM", or "2:00 AM (tomorrow)" when it is on the next day in Bengaluru (UX M3).
String endTimeOf(AppLocalizations strings, DateTime end, DateTime now) {
  final time = clockTimeOf(strings, end);
  final endDay = inIndia(end);
  final today = inIndia(now);
  final isSameDay =
      endDay.year == today.year && endDay.month == today.month && endDay.day == today.day;
  return isSameDay ? time : strings.mpStatusTomorrow(time);
}

/// "4 hours – until 6:30 PM" or "Until closing (9:00 PM)": an estimate from the server's clock as
/// the phone knows it, until the server answers (UX SCR-MP-01).
String lengthTextOf(AppLocalizations strings, StatusLength length, DateTime now) {
  final end = endTimeOf(strings, length.endFrom(now), now);
  final hours = length.hours;
  return hours == null ? strings.mpStatusUntilClosing(end) : strings.mpStatusHours(hours, end);
}

/// Today's line under the buttons: what a tap there sets.
String lengthLineOf(AppLocalizations strings, StatusLength length, DateTime now) =>
    switch (length.hours) {
      final hours? => strings.mpStatusNewLasts(hours),
      null => lengthTextOf(strings, length, now),
    };

/// Whether a 429 still holds the buttons back.
bool isWaitingOut(ChangeResult result, DateTime now) =>
    result is ChangeFailed && (result.tryAgainAt?.isAfter(now) ?? false);

/// The result line under the buttons; empty when there is nothing to say. [now] is the server's
/// time as the phone estimates it.
String resultTextOf(AppLocalizations strings, ChangeResult result, DateTime now) =>
    switch (result) {
      ChangeIdle() => '',
      ChangeSending() => strings.mpStatusSetting,
      // After a change every line uses the server's end time (UX SCR-MP-04).
      ChangeSaved(:final saved, :final wasQueued) =>
        wasQueued
            ? strings.mpStatusSentLate(
                statusLabel(strings, saved.status),
                endTimeOf(strings, saved.expiresAt, now),
              )
            : strings.mpStatusSet(
                statusLabel(strings, saved.status),
                endTimeOf(strings, saved.expiresAt, now),
              ),
      ChangeCleared() => strings.mpStatusCleared,
      ChangeQueued(:final hasReplaced) => hasReplaced ? strings.mpStatusReplaced : '',
      // The wait is over, and the buttons are on again.
      ChangeFailed(:final tryAgainAt?) when !tryAgainAt.isAfter(now) => '',
      ChangeFailed() => failureTextOf(strings, result, now),
    };

/// A refused change: 422 says why the status can't be set, 429 counts down to its `Retry-After`,
/// and no access, no connection or anything else says so.
String failureTextOf(AppLocalizations strings, ChangeFailed failed, DateTime now) {
  final problem = failed.problem;
  if (problem.status == _unprocessableStatus) {
    return failed.wasUntilClosing ? strings.mpStatusClosedNow : strings.mpStatusNotShown;
  }
  if (problem.status == _tooManyRequestsStatus) {
    final tryAgainAt = failed.tryAgainAt;
    if (tryAgainAt == null) return strings.mpCommonTryLater;
    final seconds = max(0, tryAgainAt.difference(now).inSeconds);
    return strings.mpCommonTryAgainIn(minutesAndSeconds(seconds));
  }
  if (isNoAccess(problem)) return strings.mpCommonNoAccess;
  if (problem == ApiProblem.network) return strings.mpCommonNetwork;
  return strings.genericError;
}

/// UX M5: why a waiting change was dropped, naming the branch.
String noticeTextOf(AppLocalizations strings, DropNotice notice, String branch) => switch (notice) {
  DroppedExpired(:final status) => strings.mpStatusDiscardExpired(
    statusLabel(strings, status),
    branch,
  ),
  DroppedChangedElsewhere() => strings.mpStatusDiscardChanged(branch),
  DroppedNoAccess() => strings.mpCommonNoAccess,
  DroppedRefused(:final problem) => strings.mpStatusDiscardRefused(
    branch,
    _refusalReason(strings, problem),
  ),
};

/// "Busy – 2 hours from when it's sent": a waiting change has no end time yet (UX B2).
String pendingTextOf(AppLocalizations strings, QueuedLiveStatus waiting) =>
    strings.mpStatusPendingFor(
      statusLabel(strings, waiting.status),
      strings.mpStatusDuration(waiting.durationHours),
    );

String _refusalReason(AppLocalizations strings, ApiProblem problem) =>
    problem.status == _unprocessableStatus ? strings.mpStatusNotShown : strings.genericError;
