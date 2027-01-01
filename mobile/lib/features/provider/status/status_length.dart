import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../core/provider/provider_models.dart';
import '../today/today_providers.dart';

/// How long a new status lasts: a number of hours, or until the branch closes at [closesAt].
class StatusLength {
  const StatusLength.ofHours(int this.hours) : closesAt = null;
  const StatusLength.untilClosing(DateTime this.closesAt) : hours = null;

  final int? hours;
  final DateTime? closesAt;

  DateTime endFrom(DateTime now) => closesAt ?? now.add(Duration(hours: hours!));
}

/// The length chosen for [branchId] in "For how long?", or null for the server's own. Kept for the
/// next status too (owner, 2027-01-01), while Today shows the branch.
class ChosenStatusLength extends Notifier<StatusLength?> {
  ChosenStatusLength(this.branchId);

  final String branchId;

  @override
  StatusLength? build() {
    ref.watch(providerAccountProvider);
    return null;
  }

  void choose(StatusLength length) => state = length;
}

final chosenStatusLengthProvider = NotifierProvider.autoDispose
    .family<ChosenStatusLength, StatusLength?, String>(ChosenStatusLength.new);

/// What a tap sets now. "Until closing" stops being a choice once it can't be taken, after the
/// branch closed or offline (UX M3): the server's own length comes back.
StatusLength lengthNow(
  StatusLength? chosen,
  LiveStatusOptions options,
  DateTime now, {
  required bool isOffline,
}) {
  final byDefault = StatusLength.ofHours(options.defaultHours);
  final closesAt = chosen?.closesAt;
  if (closesAt == null) return chosen ?? byDefault;
  return !isOffline && closesAt.isAfter(now) ? chosen! : byDefault;
}
