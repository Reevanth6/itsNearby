import 'package:material_ui/material_ui.dart';

/// A field with its name over it, not in it, where large letters would cut it short; a screen
/// reader hears the name at the field.
class LabelledField extends StatelessWidget {
  const LabelledField({super.key, required this.label, required this.child});

  final String label;
  final Widget child;

  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.stretch,
    spacing: 6,
    children: [
      ExcludeSemantics(child: Text(label, style: Theme.of(context).textTheme.labelLarge)),
      Semantics(label: label, child: child),
    ],
  );
}
