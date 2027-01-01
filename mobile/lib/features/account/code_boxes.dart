import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/look/brand_colors.dart';

/// How many digits a sign-in code has (DB-01.1).
const codeLength = 6;

/// A sign-in code's six boxes, drawn behind one field that shows nothing itself: so pasting, the
/// code offered above the keyboard, deleting and a screen reader all work as in any field.
class CodeBoxes extends StatefulWidget {
  const CodeBoxes({
    super.key,
    required this.code,
    required this.label,
    required this.onChanged,
    required this.isError,
  });

  final TextEditingController code;
  final String label;
  final ValueChanged<String> onChanged;
  final bool isError;

  @override
  State<CodeBoxes> createState() => _CodeBoxesState();
}

class _CodeBoxesState extends State<CodeBoxes> {
  final _focus = FocusNode();

  @override
  void dispose() {
    _focus.dispose();
    super.dispose();
  }

  /// A tap in the middle would put the next digit there, and no cursor shows it.
  void _typeAtTheEnd() =>
      widget.code.selection = TextSelection.collapsed(offset: widget.code.text.length);

  @override
  Widget build(BuildContext context) => Stack(
    children: [
      ExcludeSemantics(
        child: ListenableBuilder(
          listenable: Listenable.merge([widget.code, _focus]),
          builder: (context, _) =>
              _Boxes(digits: widget.code.text, hasFocus: _focus.hasFocus, isError: widget.isError),
        ),
      ),
      // A node of its own, so that the field is itself and not the form around it (BUG-069).
      Positioned.fill(
        child: Semantics(container: true, label: widget.label, child: _field(context)),
      ),
    ],
  );

  Widget _field(BuildContext context) => TextSelectionTheme(
    data: const TextSelectionThemeData(
      selectionColor: Colors.transparent,
      selectionHandleColor: Colors.transparent,
    ),
    child: TextField(
      controller: widget.code,
      focusNode: _focus,
      autofocus: true,
      expands: true,
      maxLines: null,
      showCursor: false,
      style: const TextStyle(color: Colors.transparent),
      keyboardType: TextInputType.number,
      // Android and iOS offer a code they saw above the keyboard (SCR-MC-18 autofill).
      autofillHints: const [AutofillHints.oneTimeCode],
      inputFormatters: [
        FilteringTextInputFormatter.digitsOnly,
        LengthLimitingTextInputFormatter(codeLength),
      ],
      onTap: _typeAtTheEnd,
      onChanged: widget.onChanged,
      // Nothing of the theme's fields: the boxes are its edges and its ground.
      decoration: const InputDecoration(
        filled: false,
        isCollapsed: true,
        border: InputBorder.none,
        enabledBorder: InputBorder.none,
        focusedBorder: InputBorder.none,
      ),
    ),
  );
}

class _Boxes extends StatelessWidget {
  const _Boxes({required this.digits, required this.hasFocus, required this.isError});

  final String digits;
  final bool hasFocus;
  final bool isError;

  @override
  Widget build(BuildContext context) => Row(
    spacing: 8,
    children: [
      for (var place = 0; place < codeLength; place++)
        Expanded(
          child: _Box(
            digit: place < digits.length ? digits[place] : '',
            isNext: hasFocus && place == digits.length,
            isError: isError,
          ),
        ),
    ],
  );
}

class _Box extends StatelessWidget {
  const _Box({required this.digit, required this.isNext, required this.isError});

  final String digit;

  /// Where the next digit goes.
  final bool isNext;
  final bool isError;

  @override
  Widget build(BuildContext context) {
    final colors = BrandColors.of(context);
    final edge = isError
        ? colors.bad
        : isNext
        ? colors.ink
        : colors.edge;
    return Container(
      constraints: const BoxConstraints(minHeight: 56),
      alignment: Alignment.center,
      decoration: BoxDecoration(
        color: colors.card,
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: edge, width: isError || isNext ? 2 : 1),
      ),
      // Large letters keep the digit inside its box.
      child: FittedBox(
        fit: BoxFit.scaleDown,
        child: Text(digit, style: Theme.of(context).textTheme.titleLarge),
      ),
    );
  }
}
