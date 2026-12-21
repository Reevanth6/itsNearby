import '../../../core/api_problem.dart';
import '../../../core/provider/live_status_queue.dart';
import 'live_status_change_state.dart';

// What API-40.12's answer does to a queued change (ST-054 m2a, design §9.3): dropped with a notice,
// or kept, and how long it then waits.

// API-40.12's answers a queued change acts on (design §9.3).
const _unauthorizedStatus = 401;
const _forbiddenStatus = 403;
const _notFoundStatus = 404;
const _conflictStatus = 409;
const _preconditionFailedStatus = 412;
const _tooManyRequestsStatus = 429;
const _unavailableStatus = 503;
const _serverErrorStatus = 500;
const _okStatus = 200;
const _multipleChoicesStatus = 300;
const _consentRequiredCode = 'consent_required';
const _idempotencyInProgressCode = 'idempotency_in_progress';

/// A `Retry-After` is clamped to this range before a queued change waits for it (design §9.3).
const _shortestWait = Duration(seconds: 1);
const _longestWait = Duration(seconds: 300);

/// How long a queued change waits after an answer that may pass but names no wait (a 5xx, a 409
/// in progress, a 401 the session got past): long enough that the answers it gets can't start a
/// loop of sends (each answer starts a pass).
const _waitWithoutRetryAfter = Duration(seconds: 30);

/// The notice a refusal drops [waiting] with, or null when it is kept: 412 changed elsewhere, 404
/// and 403 no access (a 403 for missing consents is kept), 409 for another body and any other 4xx
/// refused; 401, 409 in progress, 429 and every 5xx are kept.
DropNotice? dropFor(QueuedLiveStatus waiting, ApiProblem problem) => switch (problem.status) {
  _preconditionFailedStatus => DroppedChangedElsewhere(waiting.status),
  _notFoundStatus => DroppedNoAccess(waiting.status),
  _forbiddenStatus when problem.code != _consentRequiredCode => DroppedNoAccess(waiting.status),
  _conflictStatus when problem.code != _idempotencyInProgressCode => DroppedRefused(
    waiting.status,
    problem,
  ),
  // The same key is still being handled: its answer comes to a later send.
  _conflictStatus => null,
  final status when _isFinal(status) => DroppedRefused(waiting.status, problem),
  _ => null,
};

/// A 2xx: the server set it.
bool isSuccessStatus(int status) => status >= _okStatus && status < _multipleChoicesStatus;

/// A 4xx other than those a change waits through (401, consent, 409 in progress, 429).
bool _isFinal(int status) =>
    status >= 400 &&
    status < _serverErrorStatus &&
    status != _unauthorizedStatus &&
    status != _forbiddenStatus &&
    status != _tooManyRequestsStatus;

/// How long a kept change waits: a 429's or 503's `Retry-After` clamped to 1–300 s, else 30 s.
Duration waitAfter(ApiProblem problem) {
  final retryAfter = problem.retryAfterSeconds;
  final isLimited =
      problem.status == _tooManyRequestsStatus || problem.status == _unavailableStatus;
  if (!isLimited || retryAfter == null) return _waitWithoutRetryAfter;
  final wait = Duration(seconds: retryAfter);
  if (wait < _shortestWait) return _shortestWait;
  return wait > _longestWait ? _longestWait : wait;
}
