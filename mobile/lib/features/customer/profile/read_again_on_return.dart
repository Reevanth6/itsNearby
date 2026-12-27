import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/clock.dart';
import '../../../core/profile/branch_profile.dart';

/// How long a page of a shop or an offer is taken as current while the app is away. The API says
/// how sure a price or a stock is when it answers, and the app never works that out itself
/// (UX-DS-03), so a page left open would go on saying "In stock" (INV-06).
const currentFor = Duration(minutes: 30);

/// Reads a page again when the app comes back to it, once per return: past the business's next
/// opening or closing, as open now comes from the answer (design ST-043 §3), or after [currentFor].
mixin ReadAgainOnReturn<T extends ConsumerStatefulWidget> on ConsumerState<T> {
  late final AppLifecycleListener _lifecycle;
  late DateTime _readAt;

  /// The business whose hours the page shows.
  BranchProfileQuery get hoursQuery;

  /// Has all that the page shows read again; called through [readAgain] only.
  void invalidateReads();

  /// Reads the page again, on return or on "Try again": it is current from now.
  void readAgain() {
    _readAt = ref.read(clockProvider)();
    invalidateReads();
  }

  @override
  void initState() {
    super.initState();
    _readAt = ref.read(clockProvider)();
    _lifecycle = AppLifecycleListener(onResume: _onReturn);
  }

  @override
  void dispose() {
    _lifecycle.dispose();
    super.dispose();
  }

  void _onReturn() {
    final now = ref.read(clockProvider)();
    final change = ref.read(branchProfileProvider(hoursQuery)).value?.hours.nextChange;
    final hasChanged = change != null && !now.isBefore(change.at);
    if (hasChanged || now.difference(_readAt) >= currentFor) readAgain();
  }
}
