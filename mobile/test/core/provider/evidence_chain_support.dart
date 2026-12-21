import 'dart:async';
import 'dart:io';
import 'dart:typed_data';

import 'package:dio/dio.dart' show CancelToken;
import 'package:itsnearby/core/provider/evidence_api.dart';
import 'package:itsnearby/core/provider/evidence_chain.dart';
import 'package:itsnearby/core/provider/evidence_file.dart';
import 'package:itsnearby/core/provider/evidence_store.dart';
import 'package:itsnearby/core/provider/pick_cache.dart';
import 'package:itsnearby/core/provider/provider_models.dart';

import 'evidence_fixtures.dart';

// The chain's tests' API, store and one chain over a temporary folder (ST-054 m3b).

typedef Answer<T> = FutureOr<T> Function();

/// The API as the chain calls it, answering from queues and recording what it was asked.
class FakeEvidenceApi implements EvidenceApi {
  final calls = <String>[];
  final ticketKeys = <String>[];
  final ticketSizes = <int>[];
  final ticketKinds = <EvidenceFileKind>[];
  final hashes = <String>[];
  final attached = <(String, String, String, String?)>[];

  final tickets = <Answer<UploadTicket>>[];
  Answer<String> completed = () => 'READY';
  final statuses = <Answer<String>>[];
  Answer<void> attach = () {};

  static UploadTicket ticket(String mediaId) => UploadTicket(
    mediaId: mediaId,
    url: Uri.parse('http://localhost:9000/evidence/$mediaId'),
    headers: const {},
    expiresAt: DateTime.utc(2027),
  );

  @override
  Future<UploadTicket> createUpload({
    required String businessId,
    required EvidenceFileKind kind,
    required int sizeBytes,
    required String idempotencyKey,
    CancelToken? cancelToken,
  }) async {
    calls.add('ticket');
    ticketKeys.add(idempotencyKey);
    ticketSizes.add(sizeBytes);
    ticketKinds.add(kind);
    return tickets.isEmpty ? ticket('media-1') : await tickets.removeAt(0)();
  }

  @override
  Future<String> completeUpload(String mediaId, String sha256, {CancelToken? cancelToken}) async {
    calls.add('complete $mediaId');
    hashes.add(sha256);
    return completed();
  }

  @override
  Future<String> processingStatus(String mediaId, {CancelToken? cancelToken}) async {
    calls.add('status $mediaId');
    return statuses.isEmpty ? 'UPLOADED' : await statuses.removeAt(0)();
  }

  @override
  Future<void> attachEvidence(
    String claimId, {
    required String evidenceType,
    required String mediaId,
    String? reference,
    CancelToken? cancelToken,
  }) async {
    calls.add('attach $mediaId');
    attached.add((claimId, evidenceType, mediaId, reference));
    return attach();
  }

  @override
  Future<void> removeEvidence(String claimId, String evidenceId) => throw UnimplementedError();

  @override
  Future<ProviderClaim> respond(String claimId, String note, List<String> evidenceIds) =>
      throw UnimplementedError();
}

/// The store, answering from a queue and keeping the bytes it was given.
class FakeEvidenceStore extends EvidenceStore {
  FakeEvidenceStore()
    : super(
        trustedOrigin: Uri.parse('http://localhost:9000'),
        newClient: () => throw StateError('no client'),
        now: DateTime.now,
      );

  final results = <PutResult>[];
  final sent = <Uint8List>[];
  final sentTo = <String>[];

  /// Runs while the bytes are on their way, as a sign-out or a switch could.
  void Function() onPut = () {};

  @override
  Future<PutResult> put(
    UploadTicket ticket,
    Uint8List bytes, {
    required void Function(int percent) onProgress,
    required CancelToken cancelToken,
  }) async {
    sent.add(bytes);
    sentTo.add(ticket.mediaId);
    onPut();
    onProgress(50);
    onProgress(100);
    return results.isEmpty ? PutResult.uploaded : results.removeAt(0);
  }
}

/// One chain for user-1, its picks in a temporary folder, its waits recorded and never slept.
class ChainHarness {
  ChainHarness._(this.folder);

  static Future<ChainHarness> create() async {
    final harness = ChainHarness._(await Directory.systemTemp.createTemp('evidence_chain_test'));
    harness.chain = EvidenceChain(
      api: harness.api,
      store: harness.store,
      pickCache: PickCache(() async => harness.folder),
      userId: 'user-1',
      signedInUserId: () => harness.signedIn,
      newKey: () => 'new-key-${++harness._keys}',
      cancelToken: harness.cancelToken,
      onStage: (stage, percent) => harness.stages.add('${stage.name} $percent'),
      wait: (delay, _) async => harness.waits.add(delay),
    );
    return harness;
  }

  final Directory folder;
  final api = FakeEvidenceApi();
  final store = FakeEvidenceStore();
  final cancelToken = CancelToken();
  String? signedIn = 'user-1';
  final stages = <String>[];
  final waits = <Duration>[];
  late final EvidenceChain chain;
  var _keys = 0;

  /// Bengaluru's latitude as the EXIF rationals a stripped photo must not hold.
  final latitude = rationalBytes(gpsLatitude, Endian.little);
  final pdf = Uint8List.fromList([...asciiBytes('%PDF-1.7\n'), ...List.filled(40, 0x20)]);

  Future<void> dispose() => folder.delete(recursive: true);

  String fileOf(List<int> bytes, [String name = 'pick.bin']) {
    final file = File('${folder.path}${Platform.pathSeparator}$name')..writeAsBytesSync(bytes);
    return file.path;
  }

  EvidenceUpload request({
    String evidenceType = 'UTILITY_BILL',
    List<int>? bytes,
    String? reference,
  }) => EvidenceUpload(
    claimId: 'claim-1',
    businessId: 'business-1',
    evidenceType: evidenceType,
    path: fileOf(bytes ?? standardJpeg()),
    ticketKey: 'ticket-key',
    reference: reference,
  );
}

/// An ending as text, so a refusal's problem shows in a failure.
String describe(UploadEnd end) => switch (end) {
  UploadRefused(:final problem) => 'refused ${problem.name}',
  _ => end.runtimeType.toString(),
};
