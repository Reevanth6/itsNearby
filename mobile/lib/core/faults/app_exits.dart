import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';

import 'fault_reporter.dart';
import 'fault_words.dart';

/// A commit, as the build is told it (`APP_RELEASE`).
final releaseShape = RegExp(r'^[0-9a-f]{40}$');

const _maxTold = 5;

/// `ApplicationExitInfo`'s reasons that are faults; the rest are the app being closed as it should.
const _kinds = {4: 'crash', 5: 'native-crash', 6: 'freeze'};

/// The API took it, or never will: it isn't to be told again.
const _finalStatuses = {202, 400, 413};

/// Whether Android closed the app last time for a crash or a freeze (ST-088 design §9.3), which
/// only the next start can tell. MainActivity answers with what Android keeps; every rule is here.
class AppExits {
  AppExits({required this.now});

  /// The channel MainActivity answers.
  static const channel = MethodChannel('app.itsnearby/exits');

  final DateTime Function() now;

  /// Leaves [release] with Android, to be found beside this run's end. The phone's API level, or
  /// null when nobody answers. It never throws.
  Future<int?> mark(String release) async {
    try {
      return await channel.invokeMethod<int>('mark', release);
    } on Object catch (error) {
      debugPrint('the build was not marked: ${error.runtimeType}');
      return null;
    }
  }

  /// Tells [sender] of the crashes and freezes since the last one told, the oldest first, and marks
  /// each once the API has answered for good. Any other answer ends it until the next start. It
  /// never throws.
  Future<void> tell(FaultSender sender, Future<int?> androidVersion) async {
    try {
      final version = await androidVersion;
      if (version == null) return;
      final kept = await channel.invokeMapMethod<String, Object?>('read');
      for (final exit in _untold(kept!)) {
        final status = await sender.send({
          'kind': exit.kind,
          'name': otherName,
          'release': exit.release,
          'androidVersion': version,
        });
        if (!_finalStatuses.contains(status)) return;
        await channel.invokeMethod<void>('told', exit.at);
      }
    } on Object catch (error) {
      debugPrint('the last exits were not told: ${error.runtimeType}');
    }
  }

  List<({String kind, String release, int at})> _untold(Map<String, Object?> kept) {
    final latest = now().millisecondsSinceEpoch;
    final marked = kept['toldUntil']! as int;
    // A mark or an exit from when the phone's clock was ahead (security M-7): such a mark would
    // hide every crash until then, and such an exit would leave one.
    final toldUntil = marked > latest ? 0 : marked;
    final exits = [
      for (final exit in kept['exits']! as List<Object?>)
        if (exit
            case {'reason': final int reason, 'at': final int at, 'release': final String? release}
            // Before anything was told, an exit without a mark is of a version that didn't report.
            when _kinds.containsKey(reason) &&
                at > toldUntil &&
                at <= latest &&
                (release != null || toldUntil > 0))
          (
            kind: _kinds[reason]!,
            release: releaseShape.hasMatch(release ?? '') ? release! : unknownWord,
            at: at,
          ),
    ]..sort((one, other) => one.at.compareTo(other.at));
    return exits.take(_maxTold).toList();
  }
}
