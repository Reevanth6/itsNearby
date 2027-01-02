import 'dart:math';

import 'package:flutter/rendering.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/api_client.dart';
import '../../core/browser.dart';
import '../../core/look/state_label.dart';
import '../../l10n/generated/app_localizations.dart';

/// Opens what "Verified business" means: what was checked and what wasn't (BUG-101, D012). The
/// page is in English in every language, as the legal pages are (DEC-047).
Future<void> openVerifiedMeaning(BuildContext context) =>
    openInBrowser(context, Uri.parse('$webBaseUrl/en/legal/verified-business'));

/// What TalkBack offers on a card with the mark: the card is read as one button, so the mark can't
/// be one of its own.
Map<CustomSemanticsAction, VoidCallback> verifiedMeaningAction(BuildContext context) => {
  CustomSemanticsAction(label: AppLocalizations.of(context).verifiedMeaning): () =>
      openVerifiedMeaning(context),
};

/// "Verified business" on a card: a tap on the mark itself says what it means, and a tap beside it
/// still opens the card, whose page says it too ([VerifiedNote]). It is lower than a finger needs,
/// so the card puts [VerifiedMarkReach] around it.
class VerifiedMark extends StatelessWidget {
  const VerifiedMark({super.key});

  @override
  Widget build(BuildContext context) => GestureDetector(
    behavior: HitTestBehavior.opaque,
    onTap: () => openVerifiedMeaning(context),
    child: const _MarkBounds(child: _MarkLabel()),
  );
}

/// Gives the [VerifiedMark] in [child] every tap on the 48 dp around its middle (UX-DS-13,
/// BUG-111), while it looks as high as before: a widget by itself gets no tap outside its parent.
/// It reaches no further than [child], so the card's padding goes inside.
class VerifiedMarkReach extends SingleChildRenderObjectWidget {
  const VerifiedMarkReach({super.key, required Widget super.child});

  @override
  RenderObject createRenderObject(BuildContext context) => _RenderMarkReach();
}

class _RenderMarkReach extends RenderProxyBox {
  static const _leastTapSize = 48.0;

  @override
  bool hitTestChildren(BoxHitTestResult result, {required Offset position}) {
    final mark = _markIn(this);
    if (mark == null) return super.hitTestChildren(result, position: position);

    final shown = MatrixUtils.transformRect(mark.getTransformTo(this), Offset.zero & mark.size);
    final tappable = Rect.fromCenter(
      center: shown.center,
      width: max(shown.width, _leastTapSize),
      height: max(shown.height, _leastTapSize),
    );
    return super.hitTestChildren(
      result,
      position: tappable.contains(position) ? shown.center : position,
    );
  }

  static _RenderMarkBounds? _markIn(RenderObject parent) {
    _RenderMarkBounds? mark;
    parent.visitChildren((child) {
      mark ??= child is _RenderMarkBounds ? child : _markIn(child);
    });
    return mark;
  }
}

/// Where the mark is, for [VerifiedMarkReach].
class _MarkBounds extends SingleChildRenderObjectWidget {
  const _MarkBounds({required Widget super.child});

  @override
  RenderObject createRenderObject(BuildContext context) => _RenderMarkBounds();
}

class _RenderMarkBounds extends RenderProxyBox {}

/// The mark on a shop's or an item's page, where there is room to say what it means.
class VerifiedNote extends StatelessWidget {
  const VerifiedNote({super.key});

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        const _MarkLabel(),
        const SizedBox(height: 6),
        Text(strings.verifiedNote, style: Theme.of(context).textTheme.bodySmall),
        TextButton(
          style: TextButton.styleFrom(padding: EdgeInsets.zero),
          onPressed: () => openVerifiedMeaning(context),
          child: Text(strings.verifiedMeaning),
        ),
      ],
    );
  }
}

class _MarkLabel extends StatelessWidget {
  const _MarkLabel();

  @override
  Widget build(BuildContext context) => StateLabel(
    AppLocalizations.of(context).trustVerifiedProvider,
    tone: LabelTone.verified,
    icon: Icons.check,
  );
}
