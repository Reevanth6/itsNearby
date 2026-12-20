import 'dart:async';
import 'dart:convert';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

import '../error_reporting.dart';

// The live-status changes tapped while offline (ST-054 m2, design §9.3, DEC-060 item 4): at most
// one a branch, kept for the signed-in user only, in secure storage with the app's other stores
// (the backup rules exclude it, security S-10).

const _storageVersion = 1;
const _reading = 'while reading the queued live-status changes';

/// One change waiting to be sent: API-40.12's body exactly as the tap first sent it, with the same
/// `Idempotency-Key` (AC-m2.8) and the tag of the status it was tapped over (its `If-Match`).
class QueuedLiveStatus {
  const QueuedLiveStatus({
    required this.branchId,
    required this.status,
    required this.durationHours,
    required this.idempotencyKey,
    required this.liveStatusTag,
    required this.queuedAt,
    required this.askAfterMinutes,
    this.notBefore,
  });

  final String branchId;
  final String status;
  final int durationHours;
  final String idempotencyKey;
  final String liveStatusTag;

  /// The tap, on the phone's clock.
  final DateTime queuedAt;

  /// From `live-status-options` at the tap: older than this, the phone asks before sending.
  final int askAfterMinutes;

  /// A 429 or 503's `Retry-After`: not sent again before it.
  final DateTime? notBefore;

  Map<String, Object> get body => {'status': status, 'durationHours': durationHours};

  /// Whether the tap's duration has run out at [now]: sent now, it would set a status that has
  /// already ended (DEC-060 item 4).
  bool hasRunOutAt(DateTime now) => !now.isBefore(queuedAt.add(Duration(hours: durationHours)));

  /// Whether it is too old to send without asking at [now] (DEC-060 item 4).
  bool needsAskingAt(DateTime now) => now.difference(queuedAt) > Duration(minutes: askAfterMinutes);

  QueuedLiveStatus waitingUntil(DateTime notBefore) => QueuedLiveStatus(
    branchId: branchId,
    status: status,
    durationHours: durationHours,
    idempotencyKey: idempotencyKey,
    liveStatusTag: liveStatusTag,
    queuedAt: queuedAt,
    askAfterMinutes: askAfterMinutes,
    notBefore: notBefore,
  );

  Map<String, Object?> toJson() => {
    'branchId': branchId,
    'body': body,
    'idempotencyKey': idempotencyKey,
    'liveStatusTag': liveStatusTag,
    'queuedAt': queuedAt.toUtc().toIso8601String(),
    'askAfterMinutes': askAfterMinutes,
    'notBefore': notBefore?.toUtc().toIso8601String(),
  };

  /// Throws a [TypeError] or [FormatException] for anything but what [toJson] writes.
  factory QueuedLiveStatus.fromJson(Map<String, dynamic> json) {
    final body = json['body'] as Map<String, dynamic>;
    return QueuedLiveStatus(
      branchId: json['branchId'] as String,
      status: body['status'] as String,
      durationHours: body['durationHours'] as int,
      idempotencyKey: json['idempotencyKey'] as String,
      liveStatusTag: json['liveStatusTag'] as String,
      queuedAt: DateTime.parse(json['queuedAt'] as String),
      askAfterMinutes: json['askAfterMinutes'] as int,
      notBefore: switch (json['notBefore']) {
        null => null,
        final Object time => DateTime.parse(time as String),
      },
    );
  }
}

/// Where the queue is kept on this phone.
abstract interface class LiveStatusQueueStorage {
  Future<String?> read();

  Future<void> write(String queue);

  Future<void> delete();
}

/// The Android Keystore and the iOS Keychain, with the default options the backup rules name.
class SecureLiveStatusQueueStorage implements LiveStatusQueueStorage {
  const SecureLiveStatusQueueStorage([this._storage = const FlutterSecureStorage()]);

  static const key = 'itsnearby.provider.liveStatusQueue';

  final FlutterSecureStorage _storage;

  @override
  Future<String?> read() => _storage.read(key: key);

  @override
  Future<void> write(String queue) => _storage.write(key: key, value: queue);

  @override
  Future<void> delete() => _storage.delete(key: key);
}

final liveStatusQueueStorageProvider = Provider<LiveStatusQueueStorage>(
  (ref) => const SecureLiveStatusQueueStorage(),
);

/// The one keeper of the queue, for the whole app.
final liveStatusQueueProvider = Provider<LiveStatusQueue>(
  (ref) => LiveStatusQueue(ref.watch(liveStatusQueueStorageProvider)),
);

/// Every read and write of the queue, one after another (design §9.3, CS-45): a change queued just
/// before a sign-out can't be written after the sign-out's removal. Every operation names the user
/// it is for; a queue kept for another user, or in another version, is deleted unread, and one that
/// doesn't read is deleted and reported without its content (security S-3, S-5). No operation
/// throws: a failure is reported, and the next one goes on.
///
/// Only the account the session last adopted ([ownedBy]) may change it, and nobody after a
/// [forget] until the session adopts one again: a change that failed to connect during a sign-out,
/// after its removal was asked for but before the session ended, is not written after the removal,
/// and no reader can give the queue back to an account that has gone.
class LiveStatusQueue {
  LiveStatusQueue(this._storage);

  final LiveStatusQueueStorage _storage;
  Future<void> _tail = Future.value();

  /// The account that may change the queue: the one the session last adopted, until a [forget].
  String? _owner;

  /// The session adopted [userId]'s account: from now on it may change the queue.
  Future<void> ownedBy(String userId) => _inTurn(() async => _owner = userId);

  /// [userId]'s queued changes.
  Future<List<QueuedLiveStatus>> entriesOf(String userId) => _inTurn(() => _read(userId));

  /// Keeps [entry] for [userId], in place of the one its branch had.
  Future<void> put(String userId, QueuedLiveStatus entry) => _inTurn(() async {
    if (userId != _owner) return;
    final others = (await _read(userId)).where((kept) => kept.branchId != entry.branchId);
    await _write(userId, [...others, entry]);
  });

  /// Replaces the entry that has [entry]'s branch and key, if it is still there; a newer tap's
  /// entry is left alone.
  Future<void> replace(String userId, QueuedLiveStatus entry) => _inTurn(() async {
    if (userId != _owner) return;
    final entries = await _read(userId);
    if (!entries.any((kept) => _isSame(kept, entry.branchId, entry.idempotencyKey))) return;
    await _write(userId, [
      for (final kept in entries)
        _isSame(kept, entry.branchId, entry.idempotencyKey) ? entry : kept,
    ]);
  });

  /// Removes [branchId]'s entry only while it is still the one with [idempotencyKey] (design §9.3:
  /// compare-and-delete), so the answer to an older change never removes a newer one. Whether it
  /// was removed.
  Future<bool> remove(String userId, String branchId, String idempotencyKey) => _inTurn(() async {
    if (userId != _owner) return false;
    final entries = await _read(userId);
    final kept = [
      for (final entry in entries)
        if (!_isSame(entry, branchId, idempotencyKey)) entry,
    ];
    if (kept.length == entries.length) return false;
    await _write(userId, kept);
    return true;
  });

  /// Deletes the queue, whoever's it is: the session ended or changed account (design §9.3).
  Future<void> forget() => _inTurn(() {
    _owner = null;
    return _delete();
  });

  static bool _isSame(QueuedLiveStatus entry, String branchId, String idempotencyKey) =>
      entry.branchId == branchId && entry.idempotencyKey == idempotencyKey;

  Future<T> _inTurn<T>(Future<T> Function() operation) {
    final result = _tail.then((_) => operation());
    _tail = result.then<void>((_) {}, onError: (Object _) {});
    return result;
  }

  Future<List<QueuedLiveStatus>> _read(String userId) async {
    final String? kept;
    try {
      kept = await _storage.read();
    } on Object catch (error, stack) {
      // An unreadable store (the Keystore key was reset) holds nothing that can be sent.
      reportError(error, stack, _reading);
      return const [];
    }
    if (kept == null) return const [];
    final decoded = _decoded(kept);
    if (decoded == null) {
      // Reported without its content: it holds branch ids (security S-5).
      reportError(
        StateError('The queued live-status changes could not be read'),
        StackTrace.current,
        _reading,
      );
      await _delete();
      return const [];
    }
    if (decoded.version != _storageVersion || decoded.userId != userId) {
      await _delete();
      return const [];
    }
    return decoded.entries;
  }

  /// The queue as written, or null when it isn't: not JSON, or of another shape.
  static ({Object? version, Object? userId, List<QueuedLiveStatus> entries})? _decoded(
    String kept,
  ) {
    try {
      final json = jsonDecode(kept) as Map<String, dynamic>;
      final version = json['v'];
      if (version != _storageVersion) return (version: version, userId: null, entries: const []);
      return (
        version: version,
        userId: json['userId'] as String,
        entries: [
          for (final entry in json['entries'] as List<dynamic>)
            QueuedLiveStatus.fromJson(entry as Map<String, dynamic>),
        ],
      );
    } on FormatException {
      return null;
    } on TypeError {
      return null;
    }
  }

  Future<void> _write(String userId, List<QueuedLiveStatus> entries) async {
    if (entries.isEmpty) return _delete();
    final queue = jsonEncode({
      'v': _storageVersion,
      'userId': userId,
      'entries': [for (final entry in entries) entry.toJson()],
    });
    try {
      await _storage.write(queue);
    } on Object catch (error, stack) {
      reportError(error, stack, 'while queueing a live-status change');
    }
  }

  Future<void> _delete() async {
    try {
      await _storage.delete();
    } on Object catch (error, stack) {
      reportError(error, stack, 'while deleting the queued live-status changes');
    }
  }
}
