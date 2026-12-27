import 'package:material_ui/material_ui.dart';

/// The StepNear look's colours, light and dark (ST-097 design §1, DEC-081), as on the web. Amber is
/// a ground for ink, never a text colour: on white it is 1.8:1. `brand_theme_test.dart` measures
/// every pair that is used.
class BrandColors {
  const BrandColors._({
    required this.canvas,
    required this.card,
    required this.ink,
    required this.mutedInk,
    required this.sunken,
    required this.tile,
    required this.hairline,
    required this.edge,
    required this.verified,
    required this.verifiedGround,
    required this.good,
    required this.goodGround,
    required this.careful,
    required this.carefulGround,
    required this.guests,
    required this.guestsGround,
    required this.bad,
    required this.badGround,
  });

  static const light = BrandColors._(
    canvas: Color(0xFFF7F8FA),
    card: Color(0xFFFFFFFF),
    ink: Color(0xFF0F141E),
    mutedInk: Color(0xFF4A5260),
    sunken: Color(0xFFEEF0F4),
    tile: Color(0xFFFFF3D1),
    hairline: Color(0xFFE6E9EE),
    edge: Color(0xFF7E8794),
    verified: Color(0xFF7A5500),
    verifiedGround: Color(0xFFFFF8E1),
    good: Color(0xFF0A7A52),
    goodGround: Color(0xFFE7F6F0),
    careful: Color(0xFF924208),
    carefulGround: Color(0xFFFEF3C7),
    guests: Color(0xFF28336B),
    guestsGround: Color(0xFFE8EAF6),
    bad: Color(0xFFB71C1C),
    badGround: Color(0xFFFDE8E8),
  );

  static const dark = BrandColors._(
    canvas: Color(0xFF0F141E),
    card: Color(0xFF1A2130),
    ink: Color(0xFFF3F5F8),
    mutedInk: Color(0xFFB3BBC8),
    sunken: Color(0xFF262F41),
    tile: Color(0xFF3A2F12),
    hairline: Color(0xFF2F394C),
    edge: Color(0xFF8791A1),
    verified: Color(0xFFFFD46B),
    verifiedGround: Color(0xFF3A2F12),
    good: Color(0xFF6FDCB0),
    goodGround: Color(0xFF123528),
    careful: Color(0xFFFFCF7A),
    carefulGround: Color(0xFF3D2C0C),
    guests: Color(0xFFC3CCFF),
    guestsGround: Color(0xFF232B52),
    bad: Color(0xFFFFB4AB),
    badGround: Color(0xFF45201F),
  );

  /// The main button's ground and its words, the same in light and dark.
  static const amber = Color(0xFFFFB300);
  static const onAmber = Color(0xFF0F141E);

  static BrandColors forBrightness(Brightness brightness) =>
      brightness == Brightness.dark ? dark : light;

  static BrandColors of(BuildContext context) => forBrightness(Theme.of(context).brightness);

  /// The page behind the cards.
  final Color canvas;
  final Color card;
  final Color ink;

  /// Details and hints.
  final Color mutedInk;

  /// A quiet block on a card or the page.
  final Color sunken;

  /// Amber's tint, behind an icon or a chosen part.
  final Color tile;

  /// Between rows and around cards; never the only edge of a control.
  final Color hairline;

  /// Fields, chips and second buttons.
  final Color edge;
  final Color verified;
  final Color verifiedGround;
  final Color good;
  final Color goodGround;
  final Color careful;
  final Color carefulGround;

  /// Who can stay in a PG (ST-114).
  final Color guests;
  final Color guestsGround;
  final Color bad;
  final Color badGround;
}
