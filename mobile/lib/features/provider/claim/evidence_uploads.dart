import 'dart:async';

import 'package:dio/dio.dart' show CancelToken;
import 'package:material_ui/material_ui.dart';

import '../../../core/provider/evidence_chain.dart';
import '../../../core/provider/pick_cache.dart';

/// Makes the chain for one run, stopped by [cancelToken] and reporting to [onStage].
typedef ChainMaker = EvidenceChain Function(
  CancelToken cancelToken,
  void Function(UploadStage stage, int percent) onStage,
);

/// The add-evidence form's one upload at a time (design ST-054 §9.8): its stage, how it ended,
/// and the picked copy, kept only while a Try again may send it again. Owned by the claim screen
/// and disposed with it, which stops the run and deletes the copy (CS-41, CS-42; S-9).
class EvidenceUploads extends ChangeNotifier {
  EvidenceUploads({required this.makeChain, required this.pickCache});

  final ChainMaker makeChain;
  final PickCache pickCache;

  /// Where the run on its way is; null when none is.
  UploadStage? get stage => _stage;
  UploadStage? _stage;
  int get percent => _percent;
  var _percent = 0;

  /// How the last run ended; null before the first and while one runs.
  UploadEnd? get lastEnd => _lastEnd;
  UploadEnd? _lastEnd;

  /// A lost answer or a failure that may pass: Try again sends the same copy under the same key, so
  /// a ticket the API already gave comes back (S-51).
  bool get canRetry => _retryable != null;
  EvidenceUpload? _retryable;

  /// The scan took longer than A8's limit: Refresh asks again for the file already in the store.
  bool get canRefresh => _checking != null;
  ({EvidenceUpload request, String mediaId})? _checking;

  CancelToken? _cancelToken;
  var _isDisposed = false;

  bool get isBusy => _stage != null;

  /// Sends [request]'s file; any copy kept from before goes first.
  Future<UploadEnd> start(EvidenceUpload request) async {
    await _forgetKept();
    return _run(request, (chain) => chain.upload(request));
  }

  /// Sends the kept copy again, with its key.
  Future<UploadEnd> retry() {
    final request = _retryable!;
    _retryable = null;
    return _run(request, (chain) => chain.upload(request));
  }

  /// Asks again whether the file in the store is ready, then attaches it.
  Future<UploadEnd> refresh() {
    final (:request, :mediaId) = _checking!;
    _checking = null;
    return _run(request, (chain) => chain.resume(request, mediaId));
  }

  /// Stops the run on its way; it ends as cancelled.
  void cancel() => _cancelToken?.cancel();

  /// Another account, or none, is signed in (security S-18): the run on its way stops and a
  /// copy kept for Try again or Refresh goes, so nothing of the last account's is sent as the next.
  void leaveAccount() {
    cancel();
    unawaited(_forgetKept());
    _lastEnd = null;
    if (!_isDisposed) notifyListeners();
  }

  Future<UploadEnd> _run(
    EvidenceUpload request,
    Future<UploadEnd> Function(EvidenceChain chain) work,
  ) async {
    final cancelToken = _cancelToken = CancelToken();
    _lastEnd = null;
    _show(UploadStage.preparing, 0);
    final end = await work(makeChain(cancelToken, _show));
    _cancelToken = null;
    await _keepOrForget(request, end);
    _stage = null;
    _lastEnd = end;
    if (!_isDisposed) notifyListeners();
    return end;
  }

  Future<void> _keepOrForget(EvidenceUpload request, UploadEnd end) async {
    switch (end) {
      case UploadRefused(problem: UploadProblem.connectionLost || UploadProblem.failed)
          when !_isDisposed:
        _retryable = request;
      case UploadStillChecking(:final mediaId) when !_isDisposed:
        _checking = (request: request, mediaId: mediaId);
        await pickCache.forget(request.path);
      default:
        await pickCache.forget(request.path);
    }
  }

  void _show(UploadStage stage, int percent) {
    _stage = stage;
    _percent = percent;
    if (!_isDisposed) notifyListeners();
  }

  Future<void> _forgetKept() async {
    final kept = _retryable;
    _retryable = null;
    _checking = null;
    if (kept != null) await pickCache.forget(kept.path);
  }

  @override
  void dispose() {
    _isDisposed = true;
    cancel();
    // Not awaited: the copy goes in the background; a run on its way deletes its own as it ends.
    unawaited(_forgetKept());
    super.dispose();
  }
}
