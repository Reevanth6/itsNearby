import 'dart:async';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/features/account/sign_in_screen.dart';
import 'package:material_ui/material_ui.dart';

import '../../support/sign_in_steps.dart';
import '../../support/test_app.dart';

void main() {
  testWidgets('back waits while a request is in flight', (tester) async {
    final (:api, container: _) = await openSignIn(tester);
    final gate = Completer<void>();
    api.answers['/v1/auth/otp/challenges'] = (_) async {
      await gate.future;
      return api.challenge('challenge-1');
    };
    await fillPhoneStep(tester);
    await tester.tap(find.widgetWithText(FilledButton, 'Send code'));
    await tester.pump();
    expect(find.byType(LinearProgressIndicator), findsOneWidget);

    // The progress bar animates while busy, so frames are pumped for a while, not to settle.
    await tester.binding.handlePopRoute();
    await tester.pump(const Duration(milliseconds: 500));
    expect(find.byType(SignInScreen), findsOneWidget);

    gate.complete();
    await tester.pumpAndSettle();
    expect(find.text('We sent a code to +91XXXXXX0001.'), findsOneWidget);
  });

  testWidgets('the whole flow is in Kannada on a Kannada device (D013)', (tester) async {
    final (:api, container: _) = await openSignIn(tester, locale: const Locale('kn'));

    expect(find.widgetWithText(AppBar, 'ಸೈನ್ ಇನ್ ಮಾಡಿ'), findsOneWidget);
    expect(find.text('ನನಗೆ 18 ಅಥವಾ ಅದಕ್ಕಿಂತ ಹೆಚ್ಚು ವಯಸ್ಸಾಗಿದೆ'), findsOneWidget);
    await toCodeStep(tester);
    expect(find.text('+91XXXXXX0001 ಗೆ ಕೋಡ್ ಕಳುಹಿಸಿದ್ದೇವೆ.'), findsOneWidget);
    expect(resendLabel(tester), '30 ಸೆಕೆಂಡುಗಳಲ್ಲಿ ಕೋಡ್ ಮತ್ತೆ ಕಳುಹಿಸಿ');
    expect(
      (api.requestsTo('/v1/auth/otp/challenges').single.data as Map<String, Object?>)['locale'],
      'kn',
    );

    api.answers['/v1/auth/otp/verify'] = (_) => problem(401, 'otp_invalid');
    await verify(tester, '000000');
    expect(find.text('ತಪ್ಪಾದ ಕೋಡ್. ಇನ್ನೂ 4 ಪ್ರಯತ್ನಗಳು ಉಳಿದಿವೆ.'), findsOneWidget);
  });
}
