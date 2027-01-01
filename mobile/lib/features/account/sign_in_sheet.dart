import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/clock.dart';
import '../../core/faults/fault_words.dart';
import '../../core/look/brand_bar.dart';
import '../../core/look/brand_colors.dart';
import '../../core/notice_text.dart';
import '../../core/session.dart';
import '../../l10n/generated/app_localizations.dart';
import 'code_step.dart';
import 'consent_step.dart';
import 'phone_step.dart';
import 'sign_in_flow.dart';

/// ADR-12 return-to-action: true at once when signed in. Otherwise sign-in slides up over the
/// current page, which keeps its state, and this is true once the user has signed in; false when
/// they leave without. [reason] is the sheet's title: what they were about to do. A session missing
/// consents is asked only for them (design ST-043 §2.1).
Future<bool> ensureSignedIn(BuildContext context, WidgetRef ref, {String? reason}) async {
  final session = ref.read(sessionProvider);
  if (session is SignedInSession) return true;
  final isConsentsOnly = session is ConsentsMissingSession;
  final isSignedIn = await showModalBottomSheet<bool>(
    context: context,
    routeSettings: const RouteSettings(name: AppScreens.signIn),
    isScrollControlled: true,
    useSafeArea: true,
    builder: (_) => SignInSheet(isConsentsOnly: isConsentsOnly, reason: reason),
  );
  return isSignedIn == true;
}

/// SCR-MC-18 OTP sign-in, a sheet over the page it was asked from (ST-097, UX-56). Goes back with
/// true once signed in (ADR-12 return-to-action).
class SignInSheet extends ConsumerStatefulWidget {
  const SignInSheet({super.key, this.isConsentsOnly = false, this.reason});

  /// Only the consents, for a session that came back without them.
  final bool isConsentsOnly;

  /// "Sign in to call Sri Balaji Electricals"; null for a plain "Sign in".
  final String? reason;

  @override
  ConsumerState<SignInSheet> createState() => _SignInSheetState();
}

class _SignInSheetState extends ConsumerState<SignInSheet> {
  late final SignInFlow _flow;
  final _mobile = TextEditingController();

  @override
  void initState() {
    super.initState();
    final session = ref.read(sessionProvider.notifier);
    final clock = ref.read(clockProvider);
    _flow =
        (widget.isConsentsOnly
              ? SignInFlow.consentsOnly(session, clock)
              : SignInFlow(session, clock))
          ..addListener(_leaveOnceSignedIn);
  }

  /// Once, then the sheet is on its way out: a later countdown tick must not pop again.
  void _leaveOnceSignedIn() {
    if (!_flow.isSignedIn) return;
    _flow.removeListener(_leaveOnceSignedIn);
    Navigator.of(context).pop(true);
  }

  @override
  void dispose() {
    _flow.dispose();
    _mobile.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => ListenableBuilder(
    listenable: _flow,
    builder: (context, _) => _HeldWhileBusy(
      isBusy: _flow.isBusy,
      child: Padding(
        // Above the keyboard.
        padding: EdgeInsets.only(bottom: MediaQuery.viewInsetsOf(context).bottom),
        child: SafeArea(
          top: false,
          child: SingleChildScrollView(
            padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                _SheetTop(title: _title(AppLocalizations.of(context)), isBusy: _flow.isBusy),
                _step(),
                _RequestNotice(flow: _flow),
              ],
            ),
          ),
        ),
      ),
    ),
  );

  String _title(AppLocalizations strings) =>
      _flow.isConsentsOnly ? strings.consentAgainTitle : widget.reason ?? strings.signInTitle;

  Widget _step() {
    final challenge = _flow.challenge;
    if (_flow.isConsentsOnly) return ConsentStep(flow: _flow);
    if (challenge == null) return PhoneStep(flow: _flow, mobile: _mobile);
    return CodeStep(key: ValueKey(challenge.challengeId), flow: _flow);
  }
}

/// A request in flight finishes first, so leaving never strands a half-done sign-in. Back, the
/// cross and a tap beside the sheet ask [PopScope]; dragging a sheet down doesn't, so the drag is
/// taken here.
class _HeldWhileBusy extends StatelessWidget {
  const _HeldWhileBusy({required this.isBusy, required this.child});

  final bool isBusy;
  final Widget child;

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !isBusy,
    child: GestureDetector(
      excludeFromSemantics: true,
      behavior: HitTestBehavior.opaque,
      onVerticalDragUpdate: isBusy ? (_) {} : null,
      child: child,
    ),
  );
}

/// The handle, the logo with the cross, and why to sign in.
class _SheetTop extends StatelessWidget {
  const _SheetTop({required this.title, required this.isBusy});

  final String title;
  final bool isBusy;

  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.stretch,
    children: [
      // Its own room, so nothing moves when a request starts.
      SizedBox(height: 4, child: isBusy ? const LinearProgressIndicator() : null),
      const SizedBox(height: 8),
      Center(
        child: Container(
          width: 36,
          height: 4,
          decoration: BoxDecoration(
            color: BrandColors.of(context).edge,
            borderRadius: BorderRadius.circular(2),
          ),
        ),
      ),
      const Row(
        mainAxisAlignment: MainAxisAlignment.spaceBetween,
        children: [BrandLogo(), CloseButton()],
      ),
      Semantics(header: true, child: Text(title, style: Theme.of(context).textTheme.titleLarge)),
      const SizedBox(height: 8),
    ],
  );
}

/// The notice about the request itself (no field): an error, or "a new code is on its way".
class _RequestNotice extends StatelessWidget {
  const _RequestNotice({required this.flow});

  final SignInFlow flow;

  @override
  Widget build(BuildContext context) {
    final text = flow.noticeFor(null, AppLocalizations.of(context));
    if (text == null) return const SizedBox.shrink();
    return Padding(
      padding: const EdgeInsets.only(top: 16),
      child: NoticeText(text, isError: flow.notice!.isError),
    );
  }
}
