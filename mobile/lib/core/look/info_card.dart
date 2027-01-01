import 'package:material_ui/material_ui.dart';

import 'brand_colors.dart';

/// What a card stands out for, as a ground and an edge; its words say it too.
enum CardTint {
  attention,
  bad;

  ({Color ground, Color edge}) inColors(BrandColors colors) => switch (this) {
    attention => (ground: colors.verifiedGround, edge: BrandColors.amber),
    bad => (ground: colors.badGround, edge: colors.bad),
  };
}

/// A white card of a page with its parts one under the other, and its name as a heading.
class InfoCard extends StatelessWidget {
  const InfoCard({super.key, this.title, this.tint, required this.children});

  final String? title;

  /// For what stands out of a page's other cards.
  final CardTint? tint;
  final List<Widget> children;

  @override
  Widget build(BuildContext context) {
    final tint = this.tint?.inColors(BrandColors.of(context));
    return Card(
      margin: const EdgeInsets.only(top: 14),
      color: tint?.ground,
      shape: tint == null
          ? null
          : RoundedRectangleBorder(
              borderRadius: const BorderRadius.all(Radius.circular(16)),
              side: BorderSide(color: tint.edge),
            ),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          spacing: 8,
          children: [
            if (title case final title?)
              Semantics(
                header: true,
                child: Text(title, style: Theme.of(context).textTheme.titleMedium),
              ),
            ...children,
          ],
        ),
      ),
    );
  }
}

/// A name and what it is, on one line where the letters leave room, read as one.
class FactLine extends StatelessWidget {
  const FactLine({super.key, required this.label, required this.value});

  final String label;
  final String value;

  @override
  Widget build(BuildContext context) {
    final muted = Theme.of(context).textTheme.bodySmall;
    return MergeSemantics(
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        spacing: 12,
        children: [
          Expanded(flex: 2, child: Text(label, style: muted)),
          Expanded(
            flex: 3,
            child: Text(
              value,
              textAlign: TextAlign.end,
              style: const TextStyle(fontWeight: FontWeight.w600),
            ),
          ),
        ],
      ),
    );
  }
}

/// Rows in one card, with a line between them.
class RowsCard extends StatelessWidget {
  const RowsCard({super.key, this.margin = const EdgeInsets.only(top: 14), required this.rows});

  final EdgeInsets margin;
  final List<Widget> rows;

  @override
  Widget build(BuildContext context) => Card(
    margin: margin,
    clipBehavior: Clip.antiAlias,
    child: Column(
      children: ListTile.divideTiles(context: context, tiles: rows).toList(),
    ),
  );
}
