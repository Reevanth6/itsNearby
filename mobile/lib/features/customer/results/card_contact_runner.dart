import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/profile/contact_actions.dart';
import '../profile/contact_runner.dart';

/// Runs what a tap on a card's Call or Directions leads to, for as long as its search is on screen.
///
/// It stands over the list, keyed by the search, and not in the card: signing in reads the list
/// again, which takes the card away while the branch is still being read (BUG-047). Leaving the
/// results or searching for something else ends it, and nothing opens (architect ST-043 §9).
class CardContactRunner extends ConsumerStatefulWidget {
  const CardContactRunner({super.key, required this.child});

  final Widget child;

  /// The one over [context], a card's.
  static CardContactRunnerState of(BuildContext context) {
    final runner = context.findAncestorStateOfType<CardContactRunnerState>();
    assert(runner != null, 'A result card needs a CardContactRunner over it');
    return runner!;
  }

  @override
  ConsumerState<CardContactRunner> createState() => CardContactRunnerState();
}

class CardContactRunnerState extends ConsumerState<CardContactRunner> {
  /// Signs in first when needed, then opens [action] for [target] and counts it at [placement].
  void run(ContactTarget target, ContactAction action, ContactPlacement placement) =>
      unawaited(runContactAfterSignIn(context, ref, target, action, placement));

  @override
  Widget build(BuildContext context) => widget.child;
}
