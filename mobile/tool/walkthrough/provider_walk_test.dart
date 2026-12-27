// Journey A-02: an owner on the Android app (run after the web walkthrough's 06, against its API):
//   flutter test tool/walkthrough/provider_walk_test.dart
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'walk.dart';

void main() {
  setUpAll(loadFonts);
  tearDownAll(() => writeManifest('a02'));

  testWidgets('an owner signs in and opens the business side', (tester) async {
    const mobile = '9999900021';
    final phone = Phone(tester);
    await phone.start();
    await phone.tap(find.text('Sign in'));
    await phone.type(find.byType(TextField), mobile);
    await phone.tap(find.byType(Checkbox).at(0));
    await phone.tap(find.byType(Checkbox).at(1));
    await phone.tap(find.text('Send code'));
    await phone.type(find.byType(TextField), await phone.codeFor(mobile));
    await phone.tap(find.textContaining('Verify'));
    await phone.settle();
    await phone.shot('a02-01-home-owner', 'Home for someone who runs a business');
    await phone.tap(find.byTooltip('Account'));
    await phone.shot('a02-02-account-menu', 'The Account menu: business mode, sign out');
    phone.outline();
    await phone.tap(find.text('Switch to business mode'));
    await phone.shot(
      'a02-03-today',
      'Business mode opens on Today: verification, live status, hours, things to answer',
    );
    await phone.tap(find.text('Change'));
    await phone.shot('a02-04-status-duration', 'Change: how long the status lasts');
    phone.outline();
    await tester.pageBack();
    await phone.settle();
    await phone.tap(find.text('Busy'));
    await phone.shot('a02-05-status-busy', 'Busy pressed');
    phone.outline();
    await tester.dragUntilVisible(
      find.text('Opening hours'),
      find.byType(Scrollable).first,
      const Offset(0, -200),
    );
    await phone.tap(find.text('Opening hours'));
    await phone.shot('a02-06-hours', 'Opening hours');
    phone.outline();
    await tester.pageBack();
    await phone.settle();
    await phone.tap(find.text('Holidays and special hours'));
    await phone.shot('a02-07-special-days', 'Holidays and special hours');
    await phone.tap(find.byType(FilledButton));
    await phone.shot('a02-08-special-form', 'Add a holiday or special hours');
    phone.outline();
  });

  Future<Phone> signedIn(WidgetTester tester, String mobile) async {
    final phone = Phone(tester);
    await phone.start();
    await phone.tap(find.text('Sign in'));
    await phone.type(find.byType(TextField), mobile);
    await phone.tap(find.byType(Checkbox).at(0));
    await phone.tap(find.byType(Checkbox).at(1));
    await phone.tap(find.text('Send code'));
    await phone.type(find.byType(TextField), await phone.codeFor(mobile));
    await phone.tap(find.textContaining('Verify'));
    await phone.settle();
    return phone;
  }

  testWidgets('an owner asked for more information answers on the phone', (tester) async {
    final phone = await signedIn(tester, '9999900025');
    await phone.tap(find.byTooltip('Account'));
    await phone.tap(find.text('Switch to business mode'));
    await phone.shot('a02-20-today-claim-open', 'Today for an owner whose claim is still open');
    await phone.tap(find.text('Reply'));
    await phone.shot(
      'a02-21-claim-more-info',
      'The claim: the reviewer asks for more, and where to answer',
    );
    await tester.drag(find.byType(Scrollable).first, const Offset(0, -700));
    await phone.settle();
    await phone.shot(
      'a02-22-claim-more-info-lower',
      'The claim, further down: the files and the reply',
    );
  });

  testWidgets('a refused owner appeals on the phone', (tester) async {
    final phone = await signedIn(tester, '9999900026');
    await phone.tap(find.byTooltip('Account'));
    await phone.tap(find.text('Switch to business mode'));
    await phone.shot('a02-30-today-claim-refused', 'Today for an owner whose claim was refused');
    await phone.tap(find.text('See details'));
    await phone.shot('a02-31-claim-refused', 'The refused claim');
    await tester.drag(find.byType(Scrollable).first, const Offset(0, -700));
    await phone.settle();
    await phone.shot(
      'a02-32-claim-refused-lower',
      'The refused claim, further down: the files and the appeal',
    );
    await tester.dragUntilVisible(
      find.textContaining('ppeal').last,
      find.byType(Scrollable).first,
      const Offset(0, -300),
    );
    await phone.settle();
    await phone.shot(
      'a02-33-claim-appeal',
      'The refused claim, at its foot: the button that opens the appeal',
    );
    await phone.tap(find.text('Write your appeal'));
    await phone.shot('a02-34-appeal-form', 'Writing the appeal');
    phone.outline();
  });
}
