import '../../../core/api_problem.dart';
import '../../../core/provider/live_status_queue.dart';
import '../../../core/provider/provider_models.dart';

// What a branch's live-status changes look like on screen (ST-054 m2, design §9.3, UX B2 and M5).

/// The last change asked for a branch, as its result line reads it.
sealed class ChangeResult {
  const ChangeResult();
}

final class ChangeIdle extends ChangeResult {
  const ChangeIdle();
}

/// On its way: a tap, a queued change being sent, or a clear. One at a time a branch (design §9.3).
final class ChangeSending extends ChangeResult {
  const ChangeSending(this.status);

  /// The status being set; null while the status is being cleared.
  final String? status;
}

/// Saved; [wasQueued] when it went out on its own after the phone came back online (UX B2).
final class ChangeSaved extends ChangeResult {
  const ChangeSaved(this.saved, {required this.wasQueued});

  final SavedLiveStatus saved;
  final bool wasQueued;
}

final class ChangeCleared extends ChangeResult {
  const ChangeCleared();
}

/// Tapped while offline and kept to send later; [hasReplaced] when it took a waiting one's place.
final class ChangeQueued extends ChangeResult {
  const ChangeQueued({required this.hasReplaced});

  final bool hasReplaced;
}

/// Refused or not sent. [wasUntilClosing] tells a 422 for "Until closing" (the branch closed
/// since the read) from one for the business.
final class ChangeFailed extends ChangeResult {
  const ChangeFailed(this.problem, {this.wasUntilClosing = false, this.tryAgainAt});

  final ApiProblem problem;
  final bool wasUntilClosing;

  /// A 429's `Retry-After` on the phone's clock: the buttons wait for it (UX common states).
  final DateTime? tryAgainAt;
}

/// Why a queued change was dropped without being set (UX M5), told once until dismissed.
sealed class DropNotice {
  const DropNotice(this.status);

  /// The status the change would have set.
  final String status;
}

/// Its duration ran out while it waited.
final class DroppedExpired extends DropNotice {
  const DroppedExpired(super.status);
}

/// 412: the status changed after the tap (on the web, or another phone).
final class DroppedChangedElsewhere extends DropNotice {
  const DroppedChangedElsewhere(super.status);
}

/// 404 or 403: the branch, or the caller's role on it, is gone.
final class DroppedNoAccess extends DropNotice {
  const DroppedNoAccess(super.status);
}

/// Another refusal, said with its problem's message.
final class DroppedRefused extends DropNotice {
  const DroppedRefused(super.status, this.problem);

  final ApiProblem problem;
}

/// One branch's changes: the last result, the change waiting to be sent, and a drop to tell.
class BranchChanges {
  const BranchChanges({this.result = const ChangeIdle(), this.waiting, this.notice});

  final ChangeResult result;
  final QueuedLiveStatus? waiting;
  final DropNotice? notice;

  bool get isSending => result is ChangeSending;

  BranchChanges withResult(ChangeResult result) =>
      BranchChanges(result: result, waiting: waiting, notice: notice);

  BranchChanges withWaiting(QueuedLiveStatus? waiting) =>
      BranchChanges(result: result, waiting: waiting, notice: notice);

  BranchChanges withNotice(DropNotice? notice) =>
      BranchChanges(result: result, waiting: waiting, notice: notice);
}

/// What a tap asks for: [hours] null is "Until closing", which is never queued (design §9.3).
typedef StatusTap = ({
  String branchId,
  String status,
  int? hours,
  String liveStatusTag,
  int askAfterMinutes,
});
