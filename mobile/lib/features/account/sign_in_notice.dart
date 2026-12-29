import 'dart:math';

import '../../core/api_problem.dart';
import '../../core/wait_text.dart';
import '../../l10n/generated/app_localizations.dart';
import 'request_countdowns.dart';

// What the sign-in screen shows for each API problem (SCR-MC-18 errors, 03 §4.2 codes), the same
// mapping as the web's sign-in-errors.ts (ST-013).

/// The control a notice is about (WCAG 3.3.1); a notice about the request itself has none.
enum InvalidField { mobile, legal, code }

enum NoticeMessage {
  invalidMobile,
  legalRequired,
  invalidCode,
  wrongCode,
  codeExpired,
  attemptsUsed,
  rateLimited,
  codeSendFailed,
  codesPaused,
  accountUnavailable,
  network,
  generic,
  codeResent,
}

class SignInNotice {
  const SignInNotice(this.message, {this.field, this.attemptsLeft = 0, this.countdown});

  final NoticeMessage message;
  final InvalidField? field;

  /// For [NoticeMessage.wrongCode].
  final int attemptsLeft;

  /// A notice that names a wait counts this request's down and is gone at zero.
  final SignInRequest? countdown;

  bool get isError => message != NoticeMessage.codeResent;

  /// The notice in the screen's language, or null once its countdown has run out.
  String? text(AppLocalizations strings, RequestCountdowns countdowns) {
    final request = countdown;
    final secondsLeft = request == null ? 0 : countdowns.secondsLeft(request);
    if (request != null && secondsLeft == 0) return null;
    return switch (message) {
      NoticeMessage.invalidMobile => strings.invalidMobile,
      NoticeMessage.legalRequired => strings.legalRequired,
      NoticeMessage.invalidCode => strings.invalidCode,
      NoticeMessage.wrongCode => strings.wrongCode(attemptsLeft),
      NoticeMessage.codeExpired => strings.codeExpired,
      NoticeMessage.attemptsUsed => strings.attemptsUsed,
      NoticeMessage.rateLimited => strings.rateLimited(secondsLeft),
      NoticeMessage.codeSendFailed => strings.codeSendFailed,
      NoticeMessage.codesPaused => strings.codesPaused(waitText(strings, secondsLeft)),
      NoticeMessage.accountUnavailable => strings.accountUnavailable,
      NoticeMessage.network => strings.networkError(strings.appName),
      NoticeMessage.generic => strings.genericError,
      NoticeMessage.codeResent => strings.codeResent,
    };
  }
}

/// What a failed request means for the screen.
class SignInOutcome {
  const SignInOutcome(this.notice, {this.wait, this.isWrongCode = false, this.isSpent = false});

  final SignInNotice notice;

  /// How long the request must wait, when the API said so.
  final Duration? wait;
  final bool isWrongCode;

  /// The code can no longer be checked or resent: only a new code helps.
  final bool isSpent;
}

/// The API locks a code after the fifth wrong try (ID-02, DB-01.1). It doesn't say how many are
/// left (enumeration safety), so the screen counts its own, like the web (ST-086 may change that).
const maxCodeAttempts = 5;

/// The wait for a 429 without Retry-After.
const _defaultWaitSeconds = 60;

/// The longest limit counts a day (DB-01.1).
const _longestWaitSeconds = 86400;

SignInOutcome explain(
  ApiProblem problem,
  SignInRequest request,
  int wrongCodeCount,
) => switch (problem.code) {
  'rate_limited' => _held(
    NoticeMessage.rateLimited,
    request,
    problem.retryAfterSeconds ?? _defaultWaitSeconds,
  ),
  // DEC-005: with a wait, codes to this number are paused; without one, this code didn't go out.
  'dependency_unavailable' => switch (problem.retryAfterSeconds) {
    final int seconds when seconds > 0 => _held(NoticeMessage.codesPaused, request, seconds),
    _ => const SignInOutcome(SignInNotice(NoticeMessage.codeSendFailed)),
  },
  'validation_failed' => SignInOutcome(
    request == SignInRequest.send
        ? const SignInNotice(NoticeMessage.invalidMobile, field: InvalidField.mobile)
        : const SignInNotice(NoticeMessage.invalidCode, field: InvalidField.code),
  ),
  'otp_invalid' => _wrongCode(maxCodeAttempts - wrongCodeCount - 1),
  'otp_expired' || 'otp_already_used' || 'not_found' || 'invalid_state_transition' =>
    const SignInOutcome(SignInNotice(NoticeMessage.codeExpired), isSpent: true),
  'forbidden' => const SignInOutcome(SignInNotice(NoticeMessage.accountUnavailable)),
  'network' => const SignInOutcome(SignInNotice(NoticeMessage.network)),
  _ => const SignInOutcome(SignInNotice(NoticeMessage.generic)),
};

/// A request the API told to wait, and the notice that counts the wait down.
SignInOutcome _held(NoticeMessage message, SignInRequest request, int seconds) => SignInOutcome(
  SignInNotice(message, countdown: request),
  wait: Duration(seconds: min(seconds, _longestWaitSeconds)),
);

SignInOutcome _wrongCode(int attemptsLeft) => attemptsLeft <= 0
    ? const SignInOutcome(
        SignInNotice(NoticeMessage.attemptsUsed),
        isWrongCode: true,
        isSpent: true,
      )
    : SignInOutcome(
        SignInNotice(NoticeMessage.wrongCode, field: InvalidField.code, attemptsLeft: attemptsLeft),
        isWrongCode: true,
      );
