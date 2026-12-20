import 'dart:async';

import 'package:material_ui/material_ui.dart';

/// Builds [builder] again at the moment [nextOf] gives, and then at the next one, so a screen that
/// shows a live status stops reading it as current once it ends (INV-06, AC-m1.6), with nothing
/// else on the screen changing. Its one timer is cancelled when it is gone (CS-40).
class RebuildAt extends StatefulWidget {
  const RebuildAt({super.key, required this.clock, required this.nextOf, required this.builder});

  final DateTime Function() clock;

  /// The next moment after `now` at which what [builder] shows changes, or null for none.
  final DateTime? Function(DateTime now) nextOf;
  final Widget Function(BuildContext context, DateTime now) builder;

  @override
  State<RebuildAt> createState() => _RebuildAtState();
}

class _RebuildAtState extends State<RebuildAt> {
  Timer? _timer;

  @override
  void initState() {
    super.initState();
    _schedule();
  }

  @override
  void didUpdateWidget(RebuildAt oldWidget) {
    super.didUpdateWidget(oldWidget);
    // New data may end at another moment.
    _schedule();
  }

  @override
  void dispose() {
    _timer?.cancel();
    super.dispose();
  }

  void _schedule() {
    _timer?.cancel();
    final now = widget.clock();
    final next = widget.nextOf(now);
    _timer = next == null ? null : Timer(next.difference(now), _onTime);
  }

  /// Cancelled in [dispose], so this only runs while the widget is mounted.
  void _onTime() {
    setState(() {});
    _schedule();
  }

  @override
  Widget build(BuildContext context) => widget.builder(context, widget.clock());
}
