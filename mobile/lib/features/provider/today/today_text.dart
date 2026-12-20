import 'dart:math';

import 'package:intl/intl.dart';

import '../../../core/api_problem.dart';
import '../../../core/provider/provider_models.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../../customer/profile/hours_text.dart' show inIndia;

// The words Today puts on the screen, as the web's attention.ts and Overview.tsx do (ST-054 m1).

const _forbiddenStatus = 403;
const _notFoundStatus = 404;
const _consentRequiredCode = 'consent_required';
const _tooManyRequestsStatus = 429;
const _minutesPerHour = 60;
const _secondsPerMinute = 60;

/// A live status's name; a code the app doesn't know is shown as sent, never dropped.
String statusLabel(AppLocalizations strings, String status) => switch (status) {
  'AVAILABLE' => strings.mpStatusAvailable,
  'BUSY' => strings.mpStatusBusy,
  'UNAVAILABLE' => strings.mpStatusUnavailable,
  _ => status,
};

/// The role chip's word for [role]; a draft's creator (no role) is its owner, as on the web.
String roleLabel(AppLocalizations strings, BusinessRole? role) => switch (role) {
  BusinessRole.branchManager => strings.mpShellRoleBranchManager,
  BusinessRole.catalogEditor => strings.mpShellRoleCatalogEditor,
  BusinessRole.owner || null => strings.mpShellRoleOwner,
};

/// "6:30 PM" on Bengaluru's clock, in the app's language.
String clockTimeOf(AppLocalizations strings, DateTime moment) =>
    DateFormat.jm(strings.localeName).format(inIndia(moment));

/// "3 hours ago", as the web's `timeAgo` rounds it: minutes below an hour, else hours.
String timeAgo(AppLocalizations strings, DateTime moment, DateTime now) {
  final minutes = max(0, now.difference(moment).inMinutes);
  if (minutes < _minutesPerHour) return strings.mpTimeMinutesAgo(minutes);
  return strings.mpTimeHoursAgo((minutes / _minutesPerHour).round());
}

/// Whether [problem] says the caller can't reach the business or branch any more (AC-m1.8): the
/// API answers 404 for another tenant's id and 403 for a role that lost the permission. A 403 for
/// missing consents is not that: the session asks for them (security ST-054 S-6, m1 S-3).
bool isNoAccess(ApiProblem problem) =>
    problem.status == _notFoundStatus ||
    (problem.status == _forbiddenStatus && problem.code != _consentRequiredCode);

/// The message for a live-status change that failed.
String changeProblemText(AppLocalizations strings, ApiProblem problem) {
  if (isNoAccess(problem)) return strings.mpCommonNoAccess;
  if (problem == ApiProblem.network) return strings.mpCommonNetwork;
  if (problem.status != _tooManyRequestsStatus) return strings.genericError;
  final wait = problem.retryAfterSeconds;
  if (wait == null) return strings.mpCommonTryLater;
  return strings.mpCommonTryAgainIn(_minutesAndSeconds(wait));
}

/// "1:05" for 65 seconds (UX: the countdown is mm:ss).
String _minutesAndSeconds(int seconds) {
  final minutes = seconds ~/ _secondsPerMinute;
  final rest = (seconds % _secondsPerMinute).toString().padLeft(2, '0');
  return '$minutes:$rest';
}
