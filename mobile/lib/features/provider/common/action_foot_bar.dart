import 'package:material_ui/material_ui.dart';

import '../../../core/look/brand_colors.dart';
import '../../../l10n/generated/app_localizations.dart';

/// A page's one amber button, always in sight at its foot, with the line that tells how it went
/// above it and why it is off under it (UX Q6, N6; ST-097).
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

  @override
  Widget build(BuildContext context) {
    final colors = BrandColors.of(context);
    final why = isOffline ? AppLocalizations.of(context).mpCommonNeedsConnection : note;
    final words = Text(label, semanticsLabel: spoken, textAlign: TextAlign.center);
    return Material(
      color: colors.card,
      shape: Border(top: BorderSide(color: colors.hairline)),
      child: SafeArea(
        top: false,
        child: Padding(
          padding: const EdgeInsets.symmetric(horizontal: 16, vertical: 12),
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
