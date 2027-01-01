import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/clock.dart';
import '../../core/faults/fault_words.dart';
import '../../core/notice_text.dart';
import '../../core/session.dart';
import '../../l10n/generated/app_localizations.dart';
import 'code_step.dart';
import 'consent_step.dart';
import 'phone_step.dart';
import 'sign_in_flow.dart';

/// ADR-12 return-to-action: true at once when signed in. Otherwise sign-in opens on top of the
/// current screen, which keeps its state, and this is true once the user has signed in; false
/// when they leave without. A session missing consents is asked only for them (design ST-043
/// §2.1).
Future<bool> ensureSignedIn(BuildContext context, WidgetRef ref) async {
  final session = ref.read(sessionProvider);
  if (session is SignedInSession) return true;
  final isConsentsOnly = session is ConsentsMissingSession;
  final isSignedIn = await Navigator.of(context).push<bool>(
    MaterialPageRoute(
      settings: const RouteSettings(name: AppScreens.signIn),
      builder: (_) => SignInScreen(isConsentsOnly: isConsentsOnly),
    ),
  );
  return isSignedIn == true;
}

/// SCR-MC-18 OTP sign-in. Goes back with true once signed in (ADR-12 return-to-action).
class SignInScreen extends ConsumerStatefulWidget {
  const SignInScreen({super.key, this.isConsentsOnly = false});

  /// Only the consents, for a session that came back without them.
  final bool isConsentsOnly;

  @override
  ConsumerState<SignInScreen> createState() => _SignInScreenState();
}

class _SignInScreenState extends ConsumerState<SignInScreen> {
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

  /// Once, then the screen is on its way out: a later countdown tick must not pop again.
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
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return ListenableBuilder(
      listenable: _flow,
      builder: (context, _) {
        final challenge = _flow.challenge;
        return PopScope(
          // A request in flight finishes first, so leaving never strands a half-done sign-in.
          canPop: !_flow.isBusy,
          child: Scaffold(
            appBar: AppBar(
              title: Text(_flow.isConsentsOnly ? strings.consentAgainTitle : strings.signInTitle),
            ),
            body: ListView(
              padding: const EdgeInsets.all(16),
              children: [
                if (_flow.isBusy) const LinearProgressIndicator(),
                if (_flow.isConsentsOnly)
                  ConsentStep(flow: _flow)
                else if (challenge == null)
                  PhoneStep(flow: _flow, mobile: _mobile)
                else
                  CodeStep(key: ValueKey(challenge.challengeId), flow: _flow),
                _RequestNotice(flow: _flow),
              ],
            ),
          ),
        );
      },
    );
  }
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
