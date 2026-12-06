/// The three sign-in requests. Each has its own limits (03 §4.3), so a 429 holds only the one
/// that got it: a resend limit must not block entering the code already sent.
enum SignInRequest { send, resend, verify }

/// How long each sign-in request must still wait. Deadlines are read from the clock, not counted
/// down, so the wait is right again as soon as a paused app comes back.
class RequestCountdowns {
  RequestCountdowns(this._now);

  final DateTime Function() _now;
  final _deadlines = <SignInRequest, DateTime>{};

  void holdUntil(SignInRequest request, DateTime deadline) => _deadlines[request] = deadline;

  void holdFor(SignInRequest request, Duration wait) => holdUntil(request, _now().add(wait));

  /// Whole seconds left, rounded up; 0 once the request may go.
  int secondsLeft(SignInRequest request) {
    final deadline = _deadlines[request];
    if (deadline == null) return 0;
    final remaining = deadline.difference(_now());
    if (remaining <= Duration.zero) return 0;
    return (remaining.inMicroseconds / Duration.microsecondsPerSecond).ceil();
  }

  bool get isAnyWaiting => SignInRequest.values.any((request) => secondsLeft(request) > 0);
}
