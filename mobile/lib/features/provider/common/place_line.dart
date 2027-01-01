import 'package:material_ui/material_ui.dart';

import '../../../core/look/brand_colors.dart';

/// Whose hours a page is about: "Jayanagar · Sri Balaji Electricals & Lights" (UX M2, ST-097).
class PlaceLine extends StatelessWidget {
  const PlaceLine({super.key, required this.branchName, required this.businessName});

  final String branchName;
  final String businessName;

  @override
  Widget build(BuildContext context) => Text(
    branchName == businessName ? businessName : '$branchName · $businessName',
    style: TextStyle(color: BrandColors.of(context).mutedInk),
  );
}
