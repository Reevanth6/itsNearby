import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../api_client.dart';
import '../api_reach.dart';
import 'evidence_api.dart';

/// How a PUT to the store ended (design ST-054 §9.8 step 4). [expired]: the ticket's time passed,
/// or the store said 403, so the chain asks for one new ticket (A3). [refused]: the URL isn't the
/// trusted store's, so nothing was sent.
enum PutResult { uploaded, expired, failed, refused, cancelled }

const _storeAccepted = 200;
const _storeRefused = 403;
const _putBaseTimeout = Duration(seconds: 30);
const _putBytesPerSecond = 25000;
const _loopbackHosts = {'localhost', '127.0.0.1', '::1'};

/// The PUT's time: 30 s, plus a second for every 25 kB, as on the web.
Duration putTimeoutFor(int sizeBytes) =>
    _putBaseTimeout +
    Duration(
      milliseconds: (sizeBytes * Duration.millisecondsPerSecond / _putBytesPerSecond).ceil(),
    );

/// Whether a ticket's [url] may be sent to: the [trustedOrigin]'s scheme, host and port, and https
/// unless loopback (S-9, ST-053 S-31).
bool isTrustedUploadUrl(Uri url, Uri trustedOrigin) {
  final isSecure =
      url.scheme == 'https' || (url.scheme == 'http' && _loopbackHosts.contains(url.host));
  return isSecure &&
      url.scheme == trustedOrigin.scheme &&
      url.host == trustedOrigin.host &&
      url.port == trustedOrigin.port;
}

/// The claim file's PUT to the store, on a client of its own (S-9): no interceptor and no session,
/// so the bearer token can't go with it; only the ticket's headers; no redirect followed. A new
/// client per PUT, closed when it ends; a cancel closes it at once.
class EvidenceStore {
  EvidenceStore({required this.trustedOrigin, required this.newClient, required this.now});

  final Uri trustedOrigin;

  /// A client with no base URL and no interceptors; tests give one with a fake adapter.
  final Dio Function() newClient;
  final DateTime Function() now;

  /// PUTs [bytes] as [ticket] says, reporting each percent sent to [onProgress].
  Future<PutResult> put(
    UploadTicket ticket,
    Uint8List bytes, {
    required void Function(int percent) onProgress,
    required CancelToken cancelToken,
  }) async {
    if (!isTrustedUploadUrl(ticket.url, trustedOrigin)) return PutResult.refused;
    if (!ticket.expiresAt.isAfter(now())) return PutResult.expired;
    if (cancelToken.isCancelled) return PutResult.cancelled;
    final client = newClient();
    try {
      final answer = await client.putUri<void>(
        ticket.url,
        data: Stream.value(bytes),
        options: _optionsFor(ticket, bytes.length),
        cancelToken: cancelToken,
        onSendProgress: (sent, total) {
          if (total > 0) onProgress(sent * 100 ~/ total);
        },
      );
      return switch (answer.statusCode) {
        _storeAccepted => PutResult.uploaded,
        _storeRefused => PutResult.expired,
        _ => PutResult.failed,
      };
    } on DioException catch (error) {
      // The URL is in the error's request options: it is never reported (S-9).
      return error.type == DioExceptionType.cancel ? PutResult.cancelled : PutResult.failed;
    } finally {
      client.close(force: cancelToken.isCancelled);
    }
  }

  static Options _optionsFor(UploadTicket ticket, int sizeBytes) => Options(
    method: 'PUT',
    headers: {...ticket.headers, Headers.contentLengthHeader: '$sizeBytes'},
    followRedirects: false,
    maxRedirects: 0,
    // Every status is the chain's to read, a redirect's too: it is never followed.
    validateStatus: (_) => true,
    sendTimeout: putTimeoutFor(sizeBytes),
    receiveTimeout: putTimeoutFor(sizeBytes),
    responseType: ResponseType.plain,
  );
}

/// A plain client for the store's PUT (S-9): no base URL, no interceptor.
final evidenceStoreClientProvider = Provider<Dio Function()>((ref) => Dio.new);

final evidenceStoreProvider = Provider<EvidenceStore>(
  (ref) => EvidenceStore(
    trustedOrigin: Uri.parse(evidenceUploadOrigin),
    newClient: ref.watch(evidenceStoreClientProvider),
    // The ticket's expiry is on the API's clock.
    now: ref.watch(serverClockProvider),
  ),
);
