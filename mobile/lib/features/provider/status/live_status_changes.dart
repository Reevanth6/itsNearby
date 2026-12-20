import 'dart:async';
import 'dart:math';

import 'package:dio/dio.dart' show CancelToken;
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart' show AppLifecycleListener;

import '../../../core/api_problem.dart';
import '../../../core/api_reach.dart';
import '../../../core/clock.dart';
import '../../../core/provider/live_status_queue.dart';
import '../../../core/provider/provider_api.dart';
import '../today/today_providers.dart';
import 'live_status_change_state.dart';

export 'live_status_change_state.dart';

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

/// The signed-in account's live-status changes, every branch's (ST-054 m2, design §9.3, UX B2 and
/// M5). A tap is sent at once; one that can't reach the API is queued with its `Idempotency-Key`
/// and the tag it was tapped over, and sent after the session is restored, on resume, after any
/// answer from the API, or on "Send now". One send a branch at a time. Everything here is the
/// account's: another account, or a sign-out, builds it again empty and cancels its token at once,
/// so no send starts or ends for the account that went; their answers change nothing shown, and
/// the session deletes the stored queue, which then takes no write until it is read again
/// (security S-2, S-3).
class LiveStatusChangesNotifier extends Notifier<Map<String, BranchChanges>> {
  /// This build's account and the token that cancels its sends; a new one each build, so work
  /// started before a sign-out and a sign-in again, even as the same account, changes nothing.
  _Run? _run;
  Timer? _retryTimer;

  @override
  Map<String, BranchChanges> build() {
    final account = ref.watch(providerAccountProvider);
    final cancel = CancelToken();
    final lifecycle = AppLifecycleListener(onResume: _schedulePass);
    ref
      ..listen(apiReachProvider.select((reach) => reach.answeredCount), (_, _) => _schedulePass())
      ..onDispose(() {
        cancel.cancel();
        lifecycle.dispose();
        _retryTimer?.cancel();
      });
    final run = account == null ? null : (account: account, cancel: cancel);
    _run = run;
    if (run != null) unawaited(_load(run));
    return const {};
  }

  LiveStatusQueue get _queue => ref.read(liveStatusQueueProvider);

  ProviderApi get _api => ref.read(providerApiProvider);

  DateTime _now() => ref.read(clockProvider)();

  BranchChanges changesOf(String branchId) => state[branchId] ?? const BranchChanges();

  /// API-40.12 for a tap; queued when the API can't be reached (AC-m2.8), but never "Until
  /// closing", which needs the server's end. A tap while the branch has a send on its way is
  /// ignored, so two can't race. A waiting change for the branch is replaced (UX SCR-MP-04).
  Future<void> tap(StatusTap tap) async {
    final run = _run;
    if (run == null || changesOf(tap.branchId).isSending) return;
    final replaced = changesOf(tap.branchId).waiting;
    _update(run, tap.branchId, (changes) => changes.withResult(ChangeSending(tap.status)));
    if (replaced != null) {
      // Before the tap is sent (design §9.3): the older change can never go out after it.
      await _removeThen(run, replaced, (changes) => changes);
    }
    final key = _api.newIdempotencyKey();
    try {
      final saved = await _api.setLiveStatus(
        tap.branchId,
        tap.status,
        tap.hours,
        idempotencyKey: key,
        cancelToken: run.cancel,
      );
      _update(
        run,
        tap.branchId,
        (changes) => changes.withResult(ChangeSaved(saved, wasQueued: false)),
        isReadAgain: true,
      );
    } on ApiProblem catch (problem) {
      final hours = tap.hours;
      if (problem == ApiProblem.network && hours != null) {
        await _keepForLater(run, tap, hours, key, hasReplaced: replaced != null);
      } else {
        _update(run, tap.branchId, (changes) => changes.withResult(_failure(problem, tap)));
      }
    }
  }

  /// API-40.12's DELETE. A change waiting for the branch goes first: the clear is the newer wish.
  Future<void> clear(String branchId) async {
    final run = _run;
    if (run == null || changesOf(branchId).isSending) return;
    _update(run, branchId, (changes) => changes.withResult(const ChangeSending(null)));
    await _dropWaiting(run, branchId);
    try {
      await _api.clearLiveStatus(branchId, cancelToken: run.cancel);
      _update(
        run,
        branchId,
        (changes) => changes.withResult(const ChangeCleared()),
        isReadAgain: true,
      );
    } on ApiProblem catch (problem) {
      _update(run, branchId, (changes) => changes.withResult(_failure(problem, null)));
    }
  }

  /// "Send now": the waiting change goes now, also one old enough to be asked about.
  Future<void> sendNow(String branchId) async {
    final waiting = changesOf(branchId).waiting;
    final run = _run;
    if (run == null || waiting == null || changesOf(branchId).isSending) return;
    if (_hasRunOut(waiting)) return _drop(run, waiting, DroppedExpired(waiting.status));
    await _send(run, waiting);
  }

  /// "Cancel": the waiting change is dropped, and nothing is sent.
  Future<void> cancelWaiting(String branchId) async {
    final run = _run;
    if (run == null || changesOf(branchId).isSending) return;
    await _dropWaiting(run, branchId);
    _update(run, branchId, (changes) => changes.withResult(const ChangeIdle()));
  }

  void dismissNotice(String branchId) =>
      state = {...state, branchId: changesOf(branchId).withNotice(null)};

  Future<void> _load(_Run run) async {
    final entries = await _queue.entriesOf(run.account);
    for (final entry in entries) {
      _update(run, entry.branchId, (changes) => changes.withWaiting(entry));
    }
    _schedulePass();
  }

  Future<void> _keepForLater(
    _Run run,
    StatusTap tap,
    int hours,
    String key, {
    required bool hasReplaced,
  }) async {
    final entry = QueuedLiveStatus(
      branchId: tap.branchId,
      status: tap.status,
      durationHours: hours,
      idempotencyKey: key,
      liveStatusTag: tap.liveStatusTag,
      queuedAt: _now(),
      askAfterMinutes: tap.askAfterMinutes,
    );
    await _queue.put(run.account, entry);
    _update(
      run,
      tap.branchId,
      (changes) => changes.withWaiting(entry).withResult(ChangeQueued(hasReplaced: hasReplaced)),
    );
  }

  /// Sends what is due. Passes may overlap: each reads every branch as it reaches it, and a branch
  /// with a send on its way is passed over, so one change is never sent twice at once (§9.3).
  void _schedulePass() {
    if (_run case final run?) unawaited(_pass(run));
  }

  /// A pass of an account that has gone sends nothing (its token is cancelled), shows nothing
  /// ([_update]) and changes no queue (the queue's owner is gone).
  Future<void> _pass(_Run run) async {
    for (final branchId in state.keys.toList()) {
      final changes = changesOf(branchId);
      final waiting = changes.waiting;
      if (waiting == null || changes.isSending) continue;
      if (_hasRunOut(waiting)) {
        await _drop(run, waiting, DroppedExpired(waiting.status));
      } else if (_isDue(waiting)) {
        await _send(run, waiting);
      }
    }
    _scheduleRetry();
  }

  /// Old enough by either clock that the phone asks before sending it (DEC-060 item 4).
  bool needsAsking(QueuedLiveStatus waiting) =>
      waiting.needsAskingAt(_now()) || waiting.needsAskingAt(_serverNow());

  /// Due unless it waits for a `Retry-After`, or is old enough that the phone asks first.
  bool _isDue(QueuedLiveStatus waiting) {
    final notBefore = waiting.notBefore;
    if (notBefore != null && _now().isBefore(notBefore)) return false;
    return !needsAsking(waiting);
  }

  /// By either clock (DEC-060 item 4): the phone's, or the server's as last seen.
  bool _hasRunOut(QueuedLiveStatus waiting) =>
      waiting.hasRunOutAt(_now()) || waiting.hasRunOutAt(_serverNow());

  DateTime _serverNow() => ref.read(serverClockProvider)();

  /// A pass when the first `Retry-After` wait ends.
  void _scheduleRetry() {
    _retryTimer?.cancel();
    final now = _now();
    final waits = [
      for (final changes in state.values)
        if (changes.waiting?.notBefore case final notBefore? when notBefore.isAfter(now)) notBefore,
    ];
    if (waits.isEmpty) return;
    waits.sort();
    _retryTimer = Timer(waits.first.difference(now), _schedulePass);
  }

  Future<void> _send(_Run run, QueuedLiveStatus waiting) async {
    _update(run, waiting.branchId, (changes) => changes.withResult(ChangeSending(waiting.status)));
    try {
      final saved = await _api.sendQueued(waiting, cancelToken: run.cancel);
      await _removeThen(
        run,
        waiting,
        (changes) => changes.withResult(ChangeSaved(saved, wasQueued: true)),
        isReadAgain: true,
      );
    } on ApiProblem catch (problem) {
      // A 403 `consent_required` has ended the session by now, so the change is kept as it is (the
      // test "403 for missing consents is kept as it is" fails if that order changes).
      if (_isStillFor(run)) await _afterRefusal(run, waiting, problem);
    }
  }

  /// What a queued change's refusal does to it (design §9.3): kept, kept until a wait ends, or
  /// dropped with its notice.
  Future<void> _afterRefusal(_Run run, QueuedLiveStatus waiting, ApiProblem problem) async {
    final status = problem.status;
    final drop = switch (status) {
      _preconditionFailedStatus => DroppedChangedElsewhere(waiting.status),
      _notFoundStatus => DroppedNoAccess(waiting.status),
      _forbiddenStatus when problem.code != _consentRequiredCode => DroppedNoAccess(waiting.status),
      _conflictStatus when problem.code != _idempotencyInProgressCode => DroppedRefused(
        waiting.status,
        problem,
      ),
      // The same key is still being handled: its answer comes to a later send.
      _conflictStatus => null,
      _ when _isFinal(status) => DroppedRefused(waiting.status, problem),
      _ => null,
    };
    if (drop != null) return _drop(run, waiting, drop);
    if (_isSuccess(status)) return _setButUnread(run, waiting);
    // Not reached (offline, cancelled): kept as it is, for the next answer to start a pass.
    if (status == 0) {
      _update(run, waiting.branchId, (changes) => changes.withResult(const ChangeIdle()));
      return;
    }
    final later = waiting.waitingUntil(_now().add(_waitAfter(problem)));
    await _queue.replace(run.account, later);
    final failed = ChangeFailed(
      problem,
      tryAgainAt: problem.status == _tooManyRequestsStatus ? later.notBefore : null,
    );
    // While it is sent no tap, "Send now" or "Cancel" can change the branch's waiting change.
    _update(run, waiting.branchId, (changes) => changes.withWaiting(later).withResult(failed));
    _scheduleRetry();
  }

  /// The server set it but its answer didn't read: it is not sent again (the key would replay the
  /// same answer), and the screen reads the status afresh.
  Future<void> _setButUnread(_Run run, QueuedLiveStatus waiting) => _removeThen(
    run,
    waiting,
    (changes) => changes.withResult(const ChangeIdle()),
    isReadAgain: true,
  );

  static bool _isSuccess(int status) => status >= _okStatus && status < _multipleChoicesStatus;

  /// A 4xx other than those a change waits through (401, consent, 409 in progress, 429).
  static bool _isFinal(int status) =>
      status >= 400 &&
      status < _serverErrorStatus &&
      status != _unauthorizedStatus &&
      status != _forbiddenStatus &&
      status != _tooManyRequestsStatus;

  static Duration _waitAfter(ApiProblem problem) {
    final retryAfter = problem.retryAfterSeconds;
    final isLimited =
        problem.status == _tooManyRequestsStatus || problem.status == _unavailableStatus;
    if (!isLimited || retryAfter == null) return _waitWithoutRetryAfter;
    final wait = Duration(seconds: retryAfter);
    if (wait < _shortestWait) return _shortestWait;
    return wait > _longestWait ? _longestWait : wait;
  }

  Future<void> _drop(_Run run, QueuedLiveStatus waiting, DropNotice notice) => _removeThen(
    run,
    waiting,
    (changes) => changes.withNotice(notice).withResult(const ChangeIdle()),
  );

  Future<void> _dropWaiting(_Run run, String branchId) async {
    final waiting = changesOf(branchId).waiting;
    if (waiting != null) await _removeThen(run, waiting, (changes) => changes);
  }

  /// Removes [waiting] from the queue (compare-and-delete), then shows the branch without it and
  /// with [change]. For an account that has gone the queue changes nothing, and nothing is shown.
  Future<void> _removeThen(
    _Run run,
    QueuedLiveStatus waiting,
    BranchChanges Function(BranchChanges changes) change, {
    bool isReadAgain = false,
  }) async {
    await _queue.remove(run.account, waiting.branchId, waiting.idempotencyKey);
    _update(
      run,
      waiting.branchId,
      (changes) => change(_withoutWaiting(changes, waiting)),
      isReadAgain: isReadAgain,
    );
  }

  /// [changes] without [waiting], unless a newer tap has already taken its place.
  static BranchChanges _withoutWaiting(BranchChanges changes, QueuedLiveStatus waiting) =>
      changes.waiting?.idempotencyKey == waiting.idempotencyKey
      ? changes.withWaiting(null)
      : changes;

  ChangeResult _failure(ApiProblem problem, StatusTap? tap) {
    final retryAfter = problem.retryAfterSeconds;
    return ChangeFailed(
      problem,
      wasUntilClosing: tap != null && tap.hours == null,
      tryAgainAt: problem.status == _tooManyRequestsStatus && retryAfter != null
          ? _now().add(Duration(seconds: max(0, retryAfter)))
          : null,
    );
  }

  /// The lists and the schedule show the server's state after a change.
  void _readAgain(String branchId) {
    ref
      ..invalidate(branchesProvider)
      ..invalidate(branchScheduleProvider(branchId));
  }

  /// Shows [change] for [branchId], and reads the server's state again when [isReadAgain]; nothing
  /// once [run]'s account has gone (security ST-054 m1 S-2).
  void _update(
    _Run run,
    String branchId,
    BranchChanges Function(BranchChanges changes) change, {
    bool isReadAgain = false,
  }) {
    if (!_isStillFor(run)) return;
    state = {...state, branchId: change(changesOf(branchId))};
    if (isReadAgain) _readAgain(branchId);
  }

  /// Whether work started in [run] may still change anything: no sign-out and no other sign-in
  /// while it waited (security ST-054 m1 S-2).
  /// The account is read again too: a sign-out marks this notifier to build again, but the build
  /// waits for the next read, and an answer can come in between.
  bool _isStillFor(_Run run) =>
      ref.mounted && identical(_run, run) && ref.read(providerAccountProvider) == run.account;
}

typedef _Run = ({String account, CancelToken cancel});

final liveStatusChangesProvider =
    NotifierProvider<LiveStatusChangesNotifier, Map<String, BranchChanges>>(
      LiveStatusChangesNotifier.new,
    );
