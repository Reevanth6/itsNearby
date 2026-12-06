import 'package:material_ui/material_ui.dart';

/// A sign-in message, read out by screen readers as soon as it appears (WCAG 4.1.3); errors in the
/// theme's error colour.
class NoticeText extends StatelessWidget {
  const NoticeText(this.text, {super.key, this.isError = true});

  final String text;
  final bool isError;

  @override
  Widget build(BuildContext context) {
    final errorColor = Theme.of(context).colorScheme.error;
    return Semantics(
      liveRegion: true,
      child: Text(text, style: TextStyle(color: isError ? errorColor : null)),
    );
  }
}
