import 'dart:async';

import 'package:flutter/foundation.dart' show ChangeNotifier;

import '../../core/api_problem.dart';
import '../../core/error_reporting.dart';
import '../../core/session.dart';
import '../../l10n/generated/app_localizations.dart';
import 'request_countdowns.dart';
import 'sign_in_notice.dart';

/// SCR-MC-18 OTP sign-in, as a flow the screen shows (CS §4: no logic in widgets). Step 1: +91
/// mobile, Terms and Privacy Notice, 18 or older (LEG-02, LEG-04). Step 2: the 6-digit code. The
/// same rules as the web's sign-in form (ST-013).
class SignInFlow extends ChangeNotifier {
  SignInFlow(this._session, DateTime Function() now) : countdowns = RequestCountdowns(now);

  /// Only the consents, for a session that came back without them (design ST-043 §2.1): the code
  /// step is behind it, so leaving without them ends that session, as after a code that worked.
  SignInFlow.consentsOnly(this._session, DateTime Function() now)
    : countdowns = RequestCountdowns(now) {
    _isConsentsOnly = true;
    _isVerified = true;
  }

  static final _mobilePattern = RegExp(r'^[6-9]\d{9}$');
  static final _codePattern = RegExp(r'^\d{6}$');
  static const _tick = Duration(seconds: 1);

  final SessionNotifier _session;
  final RequestCountdowns countdowns;

  var _isConsentsOnly = false;
  var _acceptsLegal = false;
  var _isAdult = false;
  var _isUnderAgeNoticeShown = false;
  var _mobile = '';
  Challenge? _challenge;
  var _wrongCodeCount = 0;
  var _isSpent = false;
  var _isVerified = false;
  var _isSignedIn = false;
  var _isBusy = false;
  SignInNotice? _notice;
  Timer? _ticker;
  var _isDisposed = false;

  /// Asks only for the consents (no number, no code).
  bool get isConsentsOnly => _isConsentsOnly;

  bool get acceptsLegal => _acceptsLegal;
  bool get isAdult => _isAdult;

  /// LEG-02: the user didn't confirm 18 or older, so no code was sent and they stay a guest.
  bool get isUnderAgeNoticeShown => _isUnderAgeNoticeShown;

  /// The code sent, once step 1 is done; null on step 1.
  Challenge? get challenge => _challenge;

  /// The code can no longer be checked or resent: only a new code helps.
  bool get isSpent => _isSpent;

  /// The code worked; only recording the consents may be left.
  bool get isVerified => _isVerified;

  /// Signed in with the consents recorded: the screen goes back (ADR-12 return-to-action).
  bool get isSignedIn => _isSignedIn;

  bool get isBusy => _isBusy;

  /// "Send code" may go: nothing running, and no wait the API asked for (03 §4.3).
  bool get canSend => !_isBusy && countdowns.secondsLeft(SignInRequest.send) == 0;

  /// "Verify and sign in" may go: nothing running, no wait, and a code that can still be checked.
  /// After a code that worked, the retry only records the consents, so a spent code doesn't stop it.
  bool get canVerify =>
      !_isBusy && countdowns.secondsLeft(SignInRequest.verify) == 0 && (_isVerified || !_isSpent);

  /// Seconds before "Resend code" may go; once the code is spent, before "Get a new code" may,
  /// which is a new challenge and waits on the send limits.
  int get resendWaitSeconds =>
      countdowns.secondsLeft(_isSpent ? SignInRequest.send : SignInRequest.resend);

  bool get canResend => !_isBusy && resendWaitSeconds == 0;

  /// The shown notice's text when it is about [field] (WCAG 3.3.1); with a null [field], when it
  /// is about the request itself. Null otherwise, and once a rate-limit wait has run out.
  String? noticeFor(InvalidField? field, AppLocalizations strings) {
    final notice = _notice;
    if (notice == null || notice.field != field) return null;
    return notice.text(strings, countdowns);
  }

  SignInNotice? get notice => _notice;

  void setAcceptsLegal(bool acceptsLegal) {
    _acceptsLegal = acceptsLegal;
    if (acceptsLegal) _clearNoticeFor(InvalidField.legal);
    _changed();
  }

  void setIsAdult(bool isAdult) {
    _isAdult = isAdult;
    _changed();
  }

  /// Another number was typed: a wait for the last one isn't its wait (BUG-064). The API still has
  /// its own limits. The error at the box goes once [mobile] is right (BUG-068).
  void changeMobile(String mobile) {
    if (_mobilePattern.hasMatch(mobile)) _clearNoticeFor(InvalidField.mobile);
    countdowns.holdFor(SignInRequest.send, Duration.zero);
    _changed();
  }

  /// Another code was typed: the error at the box goes once [code] has its six digits (BUG-082).
  void changeCode(String code) {
    if (!_codePattern.hasMatch(code)) return;
    _clearNoticeFor(InvalidField.code);
    _changed();
  }

  void _clearNoticeFor(InvalidField field) {
    if (_notice?.field == field) _notice = null;
  }

  /// "Send code" for a 10-digit mobile number, with the message in [languageCode].
  Future<void> send(String mobile, String languageCode) async {
    _isUnderAgeNoticeShown = false;
    if (!_mobilePattern.hasMatch(mobile)) {
      return _show(const SignInNotice(NoticeMessage.invalidMobile, field: InvalidField.mobile));
    }
    if (!_acceptsLegal) {
      return _show(const SignInNotice(NoticeMessage.legalRequired, field: InvalidField.legal));
    }
    // LEG-02: under-18s stay guests; no code is sent.
    _isUnderAgeNoticeShown = !_isAdult;
    if (!_isAdult) return _show(null);
    _mobile = mobile;
    _notice = null;
    await _run(SignInRequest.send, () => _newCode(languageCode));
  }

  /// "Verify and sign in". After a code that worked, a retry only records the consents again.
  Future<void> verify(String code) async {
    final challengeId = _challenge!.challengeId;
    if (!_isVerified && !_codePattern.hasMatch(code)) {
      return _show(const SignInNotice(NoticeMessage.invalidCode, field: InvalidField.code));
    }
    _notice = null;
    await _run(SignInRequest.verify, () async {
      if (!_isVerified) {
        await _session.verifyCode(challengeId, code);
        _isVerified = true;
      }
      // ID-02.0: the consent gate needs these before any signed-in feature.
      await _session.recordRequiredConsents();
      _isSignedIn = true;
    });
  }

  /// "Continue" on the consents step: nothing is recorded until both boxes are ticked by the user
  /// (security ST-043 S-3); under 18, nothing is recorded and leaving ends the session (LEG-02).
  Future<void> confirmConsents() async {
    _isUnderAgeNoticeShown = false;
    if (!_acceptsLegal) {
      return _show(const SignInNotice(NoticeMessage.legalRequired, field: InvalidField.legal));
    }
    _isUnderAgeNoticeShown = !_isAdult;
    if (!_isAdult) return _show(null);
    _notice = null;
    await _run(SignInRequest.verify, step: 'recording the consents', () async {
      await _session.recordRequiredConsents();
      _isSignedIn = true;
    });
  }

  /// "Resend code"; once the code is spent, "Get a new code", which is a new challenge and counts
  /// against the send limits, not resend's.
  Future<void> resend(String languageCode) async {
    final challengeId = _challenge!.challengeId;
    _notice = null;
    await _run(_isSpent ? SignInRequest.send : SignInRequest.resend, () async {
      if (_isSpent) {
        await _newCode(languageCode);
      } else {
        final nextResend = await _session.resendChallenge(challengeId, languageCode);
        countdowns.holdUntil(SignInRequest.resend, nextResend);
      }
      _notice = const SignInNotice(NoticeMessage.codeResent);
    });
  }

  /// "Change number". A code that worked but whose consents failed left a session open: end it
  /// first, and wait for that.
  Future<void> changeNumber() => _run(SignInRequest.send, step: 'changing the number', () async {
    if (_isVerified) await _session.signOut();
    _isVerified = false;
    _challenge = null;
    _notice = null;
  });

  Future<void> _newCode(String languageCode) async {
    final challenge = await _session.startChallenge(_mobile, languageCode);
    _challenge = challenge;
    _wrongCodeCount = 0;
    _isSpent = false;
    countdowns.holdUntil(SignInRequest.resend, challenge.resendAvailableAt);
  }

  /// Runs [work]. [request] picks the notice and any wait a failure holds; [step] names the work in a
  /// report when it is not that request.
  Future<void> _run(SignInRequest request, Future<void> Function() work, {String? step}) async {
    _isBusy = true;
    _changed();
    try {
      await work();
    } on ApiProblem catch (problem) {
      _apply(request, explain(problem, request, _wrongCodeCount));
    } on Exception catch (error, stack) {
      // Not the API's answer: a Keystore that refused. Also reported, as it would fail every sign-in.
      _apply(request, explain(ApiProblem.unknown, request, _wrongCodeCount));
      reportError(error, stack, 'while ${step ?? 'signing in (${request.name})'}');
    } finally {
      _isBusy = false;
      _changed();
    }
  }

  void _apply(SignInRequest request, SignInOutcome outcome) {
    final wait = outcome.wait;
    if (wait != null) countdowns.holdFor(request, wait);
    if (outcome.isWrongCode) _wrongCodeCount++;
    if (outcome.isSpent) _isSpent = true;
    _notice = outcome.notice;
  }

  void _show(SignInNotice? notice) {
    _notice = notice;
    _changed();
  }

  /// Tells the screen, and while a request waits, tells it every second so the waits count down.
  void _changed() {
    if (_isDisposed) return;
    notifyListeners();
    if (_ticker != null || !countdowns.isAnyWaiting) return;
    _ticker = Timer.periodic(_tick, (ticker) {
      if (!countdowns.isAnyWaiting) {
        ticker.cancel();
        _ticker = null;
      }
      notifyListeners();
    });
  }

  @override
  void dispose() {
    _isDisposed = true;
    _ticker?.cancel();
    // Leaving after the code worked but before the consents were recorded: without them the
    // account can't use any signed-in feature (ID-02.0), so end that session instead.
    if (_isVerified && !_isSignedIn) {
      unawaited(_session.signOut().catchError(_reportSignOutFailure));
    }
    super.dispose();
  }

  /// Nobody waits for that sign-out; when the Keystore refuses, the session stays without its
  /// consents: "Sign in" asks for them, and leaving that signs out again. The failure is reported
  /// rather than lost (CS-17).
  static void _reportSignOutFailure(Object error, StackTrace stack) =>
      reportError(error, stack, 'while ending a sign-in left before its consents were recorded');
}
