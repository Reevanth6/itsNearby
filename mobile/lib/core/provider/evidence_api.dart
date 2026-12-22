import 'package:dio/dio.dart' show CancelToken;
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../api_problem.dart';
import '../session.dart';
import 'evidence_file.dart';
import 'provider_models.dart';

/// API-60.1's purpose for a claim's file.
const _claimEvidencePurpose = 'CLAIM_EVIDENCE';

/// The only method API-60.1's ticket names; anything else is an answer the phone can't use.
const _putMethod = 'PUT';

/// API-60.1's answer: where to PUT the file, with which headers, until when. Never logged, shown or
/// reported (security S-9, ST-053 S-31): the URL is signed.
class UploadTicket {
  const UploadTicket({
    required this.mediaId,
    required this.url,
    required this.headers,
    required this.expiresAt,
  });

  factory UploadTicket.fromJson(Map<String, dynamic> json) {
    final upload = json['upload'] as Map<String, dynamic>;
    if (upload['method'] != _putMethod) throw const FormatException('The ticket is not a PUT');
    return UploadTicket(
      mediaId: json['mediaId'] as String,
      url: Uri.parse(upload['url'] as String),
      headers: {
        for (final MapEntry(:key, :value) in (upload['headers'] as Map<String, dynamic>).entries)
          key: value as String,
      },
      expiresAt: DateTime.parse(upload['expiresAt'] as String),
    );
  }

  final String mediaId;
  final Uri url;
  final Map<String, String> headers;
  final DateTime expiresAt;
}

/// The calls that take a claim's file from the phone to the claim, and the reply (ST-054 m3b,
/// design §9.8), as the signed-in user. Each fails with an `ApiProblem`, also for an answer it
/// can't read; [cancelToken] stops one when the claim screen goes.
class EvidenceApi {
  EvidenceApi(this._session);

  final SessionNotifier _session;

  /// API-60.1 (Idem): a ticket for [sizeBytes] of [kind] for [businessId]'s claim. The rights box
  /// was ticked by the person (S-32); the chain asks only then.
  Future<UploadTicket> createUpload({
    required String businessId,
    required EvidenceFileKind kind,
    required int sizeBytes,
    required String idempotencyKey,
    CancelToken? cancelToken,
  }) => _session.writeSignedIn(
    'POST',
    '/v1/media/uploads',
    UploadTicket.fromJson,
    body: {
      'purpose': _claimEvidencePurpose,
      'businessId': businessId,
      'mimeType': kind.mimeType,
      'sizeBytes': sizeBytes,
      'rightsAttestation': true,
    },
    headers: {'Idempotency-Key': idempotencyKey},
    cancelToken: cancelToken,
  );

  /// API-60.2: the file is in the store, with [sha256] of the bytes sent; the scan starts. Gives
  /// the processing status: UPLOADED, READY, BLOCKED or FAILED.
  Future<String> completeUpload(String mediaId, String sha256, {CancelToken? cancelToken}) =>
      _session.writeSignedIn(
        'POST',
        '${_mediaPath(mediaId)}/complete',
        _processingStatusOf,
        body: {'sha256': sha256, 'requestAi': false},
        cancelToken: cancelToken,
      );

  /// API-60.3: where the scan is, as [completeUpload] says it.
  Future<String> processingStatus(String mediaId, {CancelToken? cancelToken}) =>
      _session.readSignedIn(_mediaPath(mediaId), _processingStatusOf, cancelToken: cancelToken);

  /// API-40.19: the scanned file [mediaId] joins [claimId] as [evidenceType], with [reference] (a
  /// GSTIN) only for a GST certificate.
  Future<void> attachEvidence(
    String claimId, {
    required String evidenceType,
    required String mediaId,
    String? reference,
    CancelToken? cancelToken,
  }) => _session.writeSignedIn(
    'POST',
    '${_claimPath(claimId)}/evidence',
    (_) {},
    body: {'evidenceType': evidenceType, 'mediaAssetId': mediaId, 'reference': ?reference},
    cancelToken: cancelToken,
  );

  /// API-40.19b: removes a file added since the latest request. A 404 is removed too: a repeat
  /// after a lost answer finds it gone (the web's `removeEvidence`); a 403 is a refusal (S-49).
  Future<void> removeEvidence(String claimId, String evidenceId) async {
    try {
      await _session.sendSignedIn(
        'DELETE',
        '${_claimPath(claimId)}/evidence/${Uri.encodeComponent(evidenceId)}',
      );
    } on ApiProblem catch (problem) {
      if (problem.status != _notFoundStatus) rethrow;
    }
  }

  /// API-40.22: the answer to an information request, [note] and the files added for it. No key:
  /// the claim's move to IN_REVIEW refuses a second reply (S-8).
  Future<ProviderClaim> respond(String claimId, String note, List<String> evidenceIds) =>
      _session.writeSignedIn(
        'POST',
        '${_claimPath(claimId)}/respond',
        ProviderClaim.fromJson,
        body: {'note': note, 'evidenceIds': evidenceIds},
      );

  static const _notFoundStatus = 404;

  static String _mediaPath(String mediaId) => '/v1/media/${Uri.encodeComponent(mediaId)}';

  static String _claimPath(String claimId) => '/v1/provider/claims/${Uri.encodeComponent(claimId)}';

  static String _processingStatusOf(Map<String, dynamic> json) =>
      json['processingStatus'] as String;
}

final evidenceApiProvider = Provider<EvidenceApi>(
  (ref) => EvidenceApi(ref.watch(sessionProvider.notifier)),
);
