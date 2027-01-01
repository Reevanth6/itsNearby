import 'package:material_ui/material_ui.dart';

/// A field's name, above it. Only for the eye: the field says it itself to a screen reader.
class FieldLabel extends StatelessWidget {
  const FieldLabel(this.text, {super.key});

  final String text;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.only(bottom: 6),
    child: ExcludeSemantics(child: Text(text, style: Theme.of(context).textTheme.labelLarge)),
  );
}
