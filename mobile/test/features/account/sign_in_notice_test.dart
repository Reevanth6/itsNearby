import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_problem.dart';
import 'package:itsnearby/features/account/request_countdowns.dart';
import 'package:itsnearby/features/account/sign_in_notice.dart';
import 'package:itsnearby/l10n/generated/app_localizations_en.dart';

// The error-to-message mapping as a table (SCR-MC-18 errors, 03 §4.2), the same as the web's.
void main() {
  final strings = AppLocalizationsEn();
  final now = DateTime.utc(2026, 12, 6, 10);

  String? shown(SignInOutcome outcome, {RequestCountdowns? countdowns}) =>
      outcome.notice.text(strings, countdowns ?? RequestCountdowns(() => now));

  SignInOutcome explainCode(String code, {SignInRequest request = SignInRequest.verify}) =>
      explain(ApiProblem(400, code), request, 0);

  test('a rate limit counts down the wait Retry-After asks for, for that request only', () {
    final outcome = explain(
      const ApiProblem(429, 'rate_limited', retryAfterSeconds: 20),
      SignInRequest.resend,
      0,
    );
    final countdowns = RequestCountdowns(() => now)..holdFor(SignInRequest.resend, outcome.wait!);

    expect(outcome.wait, const Duration(seconds: 20));
    expect(outcome.notice.countdown, SignInRequest.resend);
    expect(shown(outcome, countdowns: countdowns), 'Too many attempts. Try again in 20 s.');
    expect(shown(outcome), isNull, reason: 'gone once the wait is over');
  });

  test('a rate limit without Retry-After waits 60 s', () {
    expect(
      explain(const ApiProblem(429, 'rate_limited'), SignInRequest.send, 0).wait,
      const Duration(seconds: 60),
    );
  });

  for (final (code, request, message, field) in [
    (
      'dependency_unavailable',
      SignInRequest.send,
      "Couldn't send the code. Try again shortly.",
      null,
    ),
    (
      'validation_failed',
      SignInRequest.send,
      'Enter a 10-digit Indian mobile number starting with 6, 7, 8 or 9.',
      InvalidField.mobile,
    ),
    ('validation_failed', SignInRequest.verify, 'Enter the 6-digit code.', InvalidField.code),
    ('forbidden', SignInRequest.verify, "This account can't sign in.", null),
    (
      'network',
      SignInRequest.send,
      "We couldn't reach itsNearby. Check your connection and try again.",
      null,
    ),
    ('internal', SignInRequest.send, 'Something went wrong. Try again.', null),
  ]) {
    test('$code on $request: "$message"', () {
      final outcome = explainCode(code, request: request);

      expect(shown(outcome), message);
      expect(outcome.notice.field, field);
      expect((outcome.isSpent, outcome.isWrongCode, outcome.wait), (false, false, null));
    });
  }

  for (final code in ['otp_expired', 'otp_already_used', 'not_found', 'invalid_state_transition']) {
    test('$code spends the code: only a new one helps (err.OTP_EXPIRED)', () {
      final outcome = explainCode(code);

      expect(shown(outcome), 'Code expired. Request a new one.');
      expect(outcome.isSpent, isTrue);
    });
  }

  test(
    'a wrong code counts down the attempts, and the fifth spends the code (err.OTP_INVALID)',
    () {
      final messages = [
        for (var wrongCodeCount = 0; wrongCodeCount < maxCodeAttempts; wrongCodeCount++)
          shown(
            explain(const ApiProblem(401, 'otp_invalid'), SignInRequest.verify, wrongCodeCount),
          ),
      ];

      expect(messages, [
        'Incorrect code. 4 attempts left.',
        'Incorrect code. 3 attempts left.',
        'Incorrect code. 2 attempts left.',
        'Incorrect code. 1 attempt left.',
        'No attempts left. Request a new code.',
      ]);
      final last = explain(const ApiProblem(401, 'otp_invalid'), SignInRequest.verify, 4);
      expect((last.isWrongCode, last.isSpent, last.notice.field), (true, true, null));
      final first = explain(const ApiProblem(401, 'otp_invalid'), SignInRequest.verify, 0);
      expect(
        (first.isWrongCode, first.isSpent, first.notice.field),
        (true, false, InvalidField.code),
      );
    },
  );

  test('"a new code is on its way" is news, not an error', () {
    const notice = SignInNotice(NoticeMessage.codeResent);

    expect(notice.isError, isFalse);
    expect(notice.text(strings, RequestCountdowns(() => now)), 'A new code is on its way.');
  });

  test('every other message reads as written', () {
    final countdowns = RequestCountdowns(() => now);
    expect(
      [
        for (final message in [NoticeMessage.legalRequired, NoticeMessage.attemptsUsed])
          SignInNotice(message).text(strings, countdowns),
      ],
      [
        'Accept the Terms of Use and the Privacy Notice to continue.',
        'No attempts left. Request a new code.',
      ],
    );
  });
}
