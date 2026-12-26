import '../../core/api_problem.dart';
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

  /// A rate-limit notice counts down this request's wait and is gone at zero.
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

  /// How long the request that got a 429 must wait.
  final Duration? wait;
  final bool isWrongCode;

  /// The code can no longer be checked or resent: only a new code helps.
  final bool isSpent;
}

/// The API locks a code after the fifth wrong try (ID-02, DB-01.1). It doesn't say how many are
/// left (enumeration safety), so the screen counts its own, like the web (ST-086 may change that).
const maxCodeAttempts = 5;

/// The wait for a 429 without Retry-After.
const _defaultWait = Duration(seconds: 60);

SignInOutcome explain(ApiProblem problem, SignInRequest request, int wrongCodeCount) =>
    switch (problem.code) {
      'rate_limited' => SignInOutcome(
        SignInNotice(NoticeMessage.rateLimited, countdown: request),
        wait: switch (problem.retryAfterSeconds) {
          final int seconds => Duration(seconds: seconds),
          null => _defaultWait,
        },
      ),
      'dependency_unavailable' => const SignInOutcome(SignInNotice(NoticeMessage.codeSendFailed)),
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
