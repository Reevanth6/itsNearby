import 'package:material_ui/material_ui.dart';

import '../../../core/look/brand_colors.dart';
import '../../../l10n/generated/app_localizations.dart';

/// A page's one amber button, always in sight at its foot, with the line that tells how it went
/// above it and why it is off under it (UX Q6, N6; ST-097). It stands above an open keyboard, which
/// a `Scaffold` doesn't see to for what is at its foot (BUG-112).
class ActionFootBar extends StatelessWidget {
  const ActionFootBar({
    super.key,
    required this.label,
    required this.onPressed,
    this.icon,
    this.spoken,
    this.result = '',
    this.isOffline = false,
    this.note,
  });

  final String label;
  final VoidCallback? onPressed;
  final IconData? icon;

  /// What TalkBack reads in place of [label], as "… Opens in your browser".
  final String? spoken;

  /// Announced.
  final String result;
  final bool isOffline;

  /// Why the button is off, when it isn't the connection.
  final String? note;

  /// What must be left above the keyboard, for the page's bar, this one and the field typed in. A
  /// phone on its side has less: there the keyboard covers this bar, and the field stays in sight.
  static const _leastHeightToRise = 280.0;

  @override
  Widget build(BuildContext context) {
    final colors = BrandColors.of(context);
    final why = isOffline ? AppLocalizations.of(context).mpCommonNeedsConnection : note;
    final keyboard = MediaQuery.viewInsetsOf(context).bottom;
    final hasRoom = MediaQuery.sizeOf(context).height - keyboard >= _leastHeightToRise;
    final words = Text(label, semanticsLabel: spoken, textAlign: TextAlign.center);
    return Material(
      color: colors.card,
      shape: Border(top: BorderSide(color: colors.hairline)),
      child: SafeArea(
        top: false,
        child: Padding(
          padding: EdgeInsets.fromLTRB(16, 12, 16, 12 + (hasRoom ? keyboard : 0)),
          child: Column(
            mainAxisSize: MainAxisSize.min,
            crossAxisAlignment: CrossAxisAlignment.stretch,
            spacing: 8,
            children: [
              if (result.isNotEmpty)
                Semantics(container: true, liveRegion: true, child: Text(result)),
              if (icon case final icon?)
                FilledButton.icon(onPressed: onPressed, icon: Icon(icon), label: words)
              else
                FilledButton(onPressed: onPressed, child: words),
              if (why != null) Text(why),
            ],
          ),
        ),
      ),
    );
  }
}
