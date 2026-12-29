import 'dart:async';
import 'dart:io' show FileSystemException;
import 'dart:typed_data';

import 'package:crypto/crypto.dart';
import 'package:dio/dio.dart' show CancelToken;

import '../api_problem.dart';
import 'evidence_api.dart';
import 'evidence_file.dart';
import 'evidence_store.dart';
import 'pick_cache.dart';

// One claim file from the person's pick to the claim (ST-054 m3b, design §9.8; security S-9; the
// web's upload-chain.ts, ST-053 §27.3, §28.1 A3, A4, A8). Every step runs under the chain's guard:
// once it is cancelled, or another account is signed in, nothing more is sent.

/// What the screen shows while the file is on its way (UX U33).
enum UploadStage { preparing, uploading, checking }

/// Why a file didn't reach the claim, each with its own line (ST-053 §28.5).
enum UploadProblem {
  tooBig,
  wrongType,
  wrongTypePhoto,
  dailyLimit,
  blocked,
  connectionLost,
  failed,
}

/// How the chain ended.
sealed class UploadEnd {
  const UploadEnd();
}

final class UploadAdded extends UploadEnd {
  const UploadAdded();
}

/// The scan took longer than [pollLimit]: the file is in the store; Refresh checks again.
final class UploadStillChecking extends UploadEnd {
  const UploadStillChecking(this.mediaId);

  final String mediaId;
}

final class UploadRefused extends UploadEnd {
  const UploadRefused(this.problem, {this.mediaId});

  final UploadProblem problem;

  /// Set when only the attach failed: the file is in the store, so Try again attaches it rather
  /// than sending it again under a ticket already used (architect m3b review, S-51).
  final String? mediaId;
}

/// The claim isn't what the screen shows (a 404, 409 or 422 on the attach): it is read again.
final class UploadClaimChanged extends UploadEnd {
  const UploadClaimChanged();
}

final class UploadSignedOut extends UploadEnd {
  const UploadSignedOut();
}

final class UploadCancelled extends UploadEnd {
  const UploadCancelled();
}

/// A picked file and where it goes.
class EvidenceUpload {
  const EvidenceUpload({
    required this.claimId,
    required this.businessId,
    required this.evidenceType,
    required this.path,
    required this.ticketKey,
    this.reference,
  });

  final String claimId;
  final String businessId;
  final String evidenceType;

  /// The picker's copy in the app's cache; the screen deletes it once the chain is done with it.
  final String path;

  /// API-60.1's Idempotency-Key, made once per picked file: a Try again after a lost answer gets
  /// the same ticket back instead of spending another of the day's uploads (S-51).
  final String ticketKey;

  /// A GSTIN, only with a GST certificate.
  final String? reference;
}

/// A8: 1 s, 2 s, 4 s, then every 5 s, 2 minutes at most; then "Still checking" and Refresh.
const pollDelays = [Duration(seconds: 1), Duration(seconds: 2), Duration(seconds: 4)];
const pollEvery = Duration(seconds: 5);
const pollLimit = Duration(minutes: 2);

const storefrontPhotoType = 'STOREFRONT_PHOTO';

/// ST-120 (DEC-106): their tools, or them at work, from someone who works from home.
const workPhotoType = 'WORK_PHOTO';

/// True for a kind of evidence that is a photo; the others are documents, PDFs too.
bool isPhotoKind(String evidenceType) =>
    evidenceType == storefrontPhotoType || evidenceType == workPhotoType;

const _unauthorizedStatus = 401;
const _notFoundStatus = 404;
const _conflictStatus = 409;
const _payloadTooLargeStatus = 413;
const _unsupportedMediaTypeStatus = 415;
const _unprocessableStatus = 422;
const _tooManyRequestsStatus = 429;

/// Waits [delay], or less once [cancelToken] is cancelled. Tests pass their own.
typedef CancellableWait = Future<void> Function(Duration delay, CancelToken cancelToken);

/// The chain for one account's files on one claim screen; [cancelToken] stops it when the screen
/// goes (CS-42).
class EvidenceChain {
  EvidenceChain({
    required this.api,
    required this.store,
    required this.pickCache,
    required this.userId,
    required this.signedInUserId,
    required this.newKey,
    required this.cancelToken,
    required this.onStage,
    CancellableWait? wait,
  }) : _wait = wait ?? cancellableWait;

  final EvidenceApi api;
  final EvidenceStore store;

  /// Where the picked copy is read from.
  final PickCache pickCache;

  /// The account the chain was started for.
  final String userId;

  /// The account signed in now; null for none.
  final String? Function() signedInUserId;

  /// A new Idempotency-Key, for the one new ticket an expired one is replaced with (A3).
  final String Function() newKey;
  final CancelToken cancelToken;
  final void Function(UploadStage stage, int percent) onStage;
  final CancellableWait _wait;

  /// The whole chain for [request]'s file.
  Future<UploadEnd> upload(EvidenceUpload request) async {
    try {
      onStage(UploadStage.preparing, 0);
      final (bytes, kind) = await _prepare(request);
      final sha256Hex = sha256.convert(bytes).toString();
      final mediaId = await _sendBytes(request, bytes, kind);
      await _complete(mediaId, sha256Hex);
      return await _attach(request, mediaId);
    } on _Ended catch (ended) {
      return ended.end;
    }
  }

  /// "Refresh" after the poll's limit: the file is in the store; check again, then attach.
  Future<UploadEnd> resume(EvidenceUpload request, String mediaId) async {
    try {
      onStage(UploadStage.checking, 100);
      await _waitUntilReady(mediaId);
      return await _attach(request, mediaId);
    } on _Ended catch (ended) {
      return ended.end;
    }
  }

  /// The bytes that will be sent and hashed: the file as it is, a document photo without its
  /// location (DEC-060 item 5); their type from their signature, never the file's name (S-35).
  Future<(Uint8List, EvidenceFileKind)> _prepare(EvidenceUpload request) async {
    final Uint8List? original;
    try {
      original = await pickCache.read(request.path, maxBytes: evidenceMaxBytes);
    } on FileSystemException {
      // The copy went, or can't be read (security S-19): another file is needed. Not reported:
      // the error holds the copy's path, the document's own name.
      throw _refused(UploadProblem.blocked);
    }
    if (original == null || original.isEmpty) throw _refused(UploadProblem.tooBig);
    final kind = fileKindOf(original);
    if (kind == null || (isPhotoKind(request.evidenceType) && kind == EvidenceFileKind.pdf)) {
      throw _refused(_wrongTypeFor(request.evidenceType));
    }
    // A storefront photo keeps its geotag: it is evidence (PROV-02.2, S-8). A work photo's would
    // say where someone lives, so it goes, as a document's does (ST-120).
    final bytes = request.evidenceType == storefrontPhotoType
        ? original
        : withoutLocation(original, kind);
    // A file that can't be walked to its end: the server's scan would block it too.
    if (bytes == null) throw _refused(UploadProblem.blocked);
    _checkGuard();
    return (bytes, kind);
  }

  /// A3: the file's key for its first ticket; a ticket that expired before or during the PUT is
  /// asked for once more, with a new key, since the same key would give the same ticket back.
  /// Gives the media id.
  Future<String> _sendBytes(EvidenceUpload request, Uint8List bytes, EvidenceFileKind kind) async {
    for (final key in [request.ticketKey, newKey()]) {
      final ticket = await _askForTicket(request, bytes.length, kind, key);
      // The ticket's answer may come after a sign-out or a switch: no byte goes then (S-18).
      _checkGuard();
      onStage(UploadStage.uploading, 0);
      final result = await store.put(
        ticket,
        bytes,
        onProgress: (percent) => onStage(UploadStage.uploading, percent),
        cancelToken: cancelToken,
      );
      switch (result) {
        case PutResult.uploaded:
          return ticket.mediaId;
        case PutResult.expired:
          continue;
        case PutResult.failed:
          throw _refused(UploadProblem.connectionLost);
        case PutResult.refused:
          // S-9: a store other than the build's is never sent to; its URL isn't written anywhere.
          throw _refused(UploadProblem.failed);
        case PutResult.cancelled:
          throw const _Ended(UploadCancelled());
      }
    }
    throw _refused(UploadProblem.failed);
  }

  Future<UploadTicket> _askForTicket(
    EvidenceUpload request,
    int sizeBytes,
    EvidenceFileKind kind,
    String key,
  ) async {
    _checkGuard();
    try {
      return await api.createUpload(
        businessId: request.businessId,
        kind: kind,
        sizeBytes: sizeBytes,
        idempotencyKey: key,
        cancelToken: cancelToken,
      );
    } on ApiProblem catch (problem) {
      _checkGuard();
      throw switch (problem.status) {
        _tooManyRequestsStatus => _refused(UploadProblem.dailyLimit),
        _payloadTooLargeStatus => _refused(UploadProblem.tooBig),
        _unsupportedMediaTypeStatus => _refused(_wrongTypeFor(request.evidenceType)),
        _ => _Ended.of(problem),
      };
    }
  }

  /// API-60.2, then API-60.3 until the scan ends: returns once the file is READY.
  Future<void> _complete(String mediaId, String sha256Hex) async {
    _checkGuard();
    onStage(UploadStage.checking, 100);
    final String status;
    try {
      status = await api.completeUpload(mediaId, sha256Hex, cancelToken: cancelToken);
    } on ApiProblem catch (problem) {
      _checkGuard();
      throw _Ended.of(problem);
    }
    if (!_isReady(status)) await _waitUntilReady(mediaId);
  }

  Future<void> _waitUntilReady(String mediaId) async {
    var waited = Duration.zero;
    for (var round = 0; waited < pollLimit; round++) {
      final delay = round < pollDelays.length ? pollDelays[round] : pollEvery;
      await _wait(delay, cancelToken);
      waited += delay;
      _checkGuard();
      try {
        if (_isReady(await api.processingStatus(mediaId, cancelToken: cancelToken))) return;
      } on ApiProblem catch (problem) {
        _checkGuard();
        // A purged asset (404) can't come back; a lost answer is asked again at the next round.
        if (problem.status == _notFoundStatus) throw _refused(UploadProblem.failed);
        if (problem.status == _unauthorizedStatus) throw const _Ended(UploadSignedOut());
      }
    }
    throw _Ended(UploadStillChecking(mediaId));
  }

  Future<UploadEnd> _attach(EvidenceUpload request, String mediaId) async {
    _checkGuard();
    try {
      await api.attachEvidence(
        request.claimId,
        evidenceType: request.evidenceType,
        mediaId: mediaId,
        reference: request.reference,
        cancelToken: cancelToken,
      );
      return const UploadAdded();
    } on ApiProblem catch (problem) {
      _checkGuard();
      // A 409 (the same file, or 5 already), a 422 (the claim moved on) or a 404: the claim isn't
      // what the screen shows; it is read again and says what it now holds (§27.3).
      return switch (problem.status) {
        _conflictStatus || _unprocessableStatus || _notFoundStatus => const UploadClaimChanged(),
        _ => switch (_Ended.of(problem).end) {
          UploadRefused(:final problem) => UploadRefused(problem, mediaId: mediaId),
          final end => end,
        },
      };
    }
  }

  /// The chain goes no further once it is cancelled, or another account (or none) is signed in
  /// (S-3).
  void _checkGuard() {
    if (cancelToken.isCancelled) throw const _Ended(UploadCancelled());
    if (signedInUserId() != userId) throw const _Ended(UploadSignedOut());
  }

  /// A8's ends: READY goes on; BLOCKED and FAILED stop the chain; anything else (UPLOADED) waits.
  static bool _isReady(String processingStatus) => switch (processingStatus) {
    'READY' => true,
    // UX U33: never "virus"; the reason stays with the team.
    'BLOCKED' => throw _refused(UploadProblem.blocked),
    'FAILED' => throw _refused(UploadProblem.failed),
    _ => false,
  };
}

/// How a step ended the chain; [EvidenceChain.upload] and [EvidenceChain.resume] give its [end].
class _Ended implements Exception {
  const _Ended(this.end);

  /// An API problem no step reads on its own.
  factory _Ended.of(ApiProblem problem) => switch (problem.status) {
    _unauthorizedStatus => const _Ended(UploadSignedOut()),
    0 when problem.code == ApiProblem.network.code => _refused(UploadProblem.connectionLost),
    _ => _refused(UploadProblem.failed),
  };

  final UploadEnd end;
}

_Ended _refused(UploadProblem problem) => _Ended(UploadRefused(problem));

/// A photo is only JPG or PNG, and says so (ST-053 §28.5).
UploadProblem _wrongTypeFor(String evidenceType) =>
    isPhotoKind(evidenceType) ? UploadProblem.wrongTypePhoto : UploadProblem.wrongType;

/// Waits [delay], or ends early when [cancelToken] is cancelled; leaves no timer behind.
Future<void> cancellableWait(Duration delay, CancelToken cancelToken) {
  if (cancelToken.isCancelled) return Future.value();
  final done = Completer<void>();
  final timer = Timer(delay, done.complete);
  unawaited(
    cancelToken.whenCancel.then((_) {
      timer.cancel();
      if (!done.isCompleted) done.complete();
    }),
  );
  return done.future;
}
