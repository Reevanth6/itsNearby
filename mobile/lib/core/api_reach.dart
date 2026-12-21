// Android and iOS only, as session.dart: dart:io is not on a web build.
import 'dart:io' show HttpDate, HttpException;

import 'package:flutter_riverpod/flutter_riverpod.dart';

import 'clock.dart';

/// What the app last heard from the API (ST-054 m2, design §9.3): whether it could reach it, when
/// it last answered, and how far the phone's clock is from the server's. The session tells it about
/// every call it makes; there is no connectivity package (design §9.3), so "offline" means the last
/// call could not reach the API.
class ApiReach {
  const ApiReach({
    this.isOffline = false,
    this.answeredCount = 0,
    this.lastAnsweredAt,
    this.serverOffset = Duration.zero,
  });

  final bool isOffline;

  /// How many answers came; it grows by one with each, so a listener can act on every one.
  final int answeredCount;

  /// When the last answer came, on the phone's clock ("Last loaded {time}", UX Q6).
  final DateTime? lastAnsweredAt;

  /// The server's `Date` less the phone's clock when that answer came (UX N3), zero until one
  /// carried a `Date` that parses.
  final Duration serverOffset;
}

class ApiReachNotifier extends Notifier<ApiReach> {
  @override
  ApiReach build() => const ApiReach();

  /// An answer came, of any status: the API was reached. [date] is its `Date` header.
  void answered(String? date) {
    final now = ref.read(clockProvider)();
    state = ApiReach(
      answeredCount: state.answeredCount + 1,
      lastAnsweredAt: now,
      serverOffset: switch (parseHttpDate(date)) {
        final DateTime sentAt => sentAt.difference(now),
        null => state.serverOffset,
      },
    );
  }

  /// A call could not reach the API, or got no answer in time.
  void unreachable() => state = ApiReach(
    isOffline: true,
    answeredCount: state.answeredCount,
    lastAnsweredAt: state.lastAnsweredAt,
    serverOffset: state.serverOffset,
  );
}

/// An HTTP `Date` header's moment; null when there is none or it doesn't parse.
DateTime? parseHttpDate(String? date) {
  if (date == null) return null;
  try {
    return HttpDate.parse(date);
  } on HttpException {
    return null;
  }
}

final apiReachProvider = NotifierProvider<ApiReachNotifier, ApiReach>(ApiReachNotifier.new);

/// The server's time as the phone estimates it: its own clock plus the last offset measured. Times
/// the server set (a live status's end) are compared with this, so a phone set wrong doesn't end
/// them early or late (UX N3).
final serverClockProvider = Provider<DateTime Function()>((ref) {
  final clock = ref.watch(clockProvider);
  final offset = ref.watch(apiReachProvider.select((reach) => reach.serverOffset));
  return () => clock().add(offset);
});
