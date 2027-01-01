// Journey A-01: a customer on the Android app (run after the web walkthrough's 10, against its
// API):
//   flutter test tool/walkthrough/customer_walk_test.dart
import 'package:flutter_test/flutter_test.dart';
import 'package:material_ui/material_ui.dart';

import 'walk.dart';

void main() {
  setUpAll(loadFonts);
  tearDownAll(() => writeManifest('a01'));

  testWidgets('a guest opens the app, chooses an area and browses', (tester) async {
    final phone = Phone(tester);
    await phone.start();
    await phone.shot('a01-01-home', 'Home on first start: the area is guessed from the network');
    await phone.tap(find.text('Change area'));
    await phone.shot('a01-02-area-picker', 'The area picker');
    phone.outline();
    await phone.tap(find.textContaining('current location'));
    await phone.shot('a01-03-area-current', 'After "Use current location"');
    await phone.tap(find.text('All categories'));
    await phone.shot('a01-04-all-categories', 'All categories');
    phone.outline();
    await phone.tap(find.text('Home services'));
    await phone.shot('a01-05-category-group', 'One group of categories');
    phone.outline();
    await phone.tap(find.text('Plumbing'));
    await phone.shot('a01-06-category-results', 'Results for a category');
    phone.outline();
  });

  testWidgets('a guest searches and filters', (tester) async {
    final phone = Phone(tester);
    await phone.start();
    await phone.tap(find.text('Change area'));
    await phone.tap(find.textContaining('current location'));
    await phone.tap(find.text('Product, service or shop'));
    await phone.shot('a01-10-search-empty', 'The search screen before typing');
    phone.outline();
    await phone.type(find.byType(TextField), 'hav');
    await phone.shot('a01-11-search-suggestions', 'Suggestions while typing');
    phone.outline();
    await phone.type(find.byType(TextField), 'havells fan');
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await phone.settle();
    await phone.shot('a01-12-results', 'Results for "havells fan"');
    await phone.tap(find.text('Open now'));
    await phone.shot('a01-17-results-open-now', 'The quick choice "Open now" pressed');
    await phone.tap(find.text('Open now'));
    await phone.tap(find.text('Filters'));
    await phone.shot('a01-13-filters', 'The filter sheet');
    phone.outline();
    await phone.back();
    await phone.tap(find.text('Havells Pacer ceiling fan 1200 mm'));
    await phone.shot('a01-14-product', "A product's screen");
    phone.outline();
    await phone.tap(find.textContaining('Sri Balaji Electricals'));
    await phone.shot('a01-15-shop', "A shop's screen as a guest");
    phone.outline();
    await tester.dragUntilVisible(
      find.text('Report wrong info'),
      find.byType(Scrollable).first,
      const Offset(0, -300),
    );
    await phone.settle();
    await phone.shot('a01-16-shop-lower', "The shop's screen, further down");
    phone.outline();
  });

  testWidgets('a guest signs in to call, and reports wrong information', (tester) async {
    const mobile = '9999900012';
    final phone = Phone(tester);
    await phone.start();
    await phone.tap(find.text('Change area'));
    await phone.tap(find.textContaining('current location'));
    await phone.tap(find.text('Product, service or shop'));
    await phone.type(find.byType(TextField), 'havells fan');
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await phone.settle();
    await phone.tap(find.text('Sign in to call'));
    await phone.shot('a01-20-sign-in', 'Sign in to call slides sign-in up over the results');
    phone.outline();
    await phone.type(find.byType(TextField), mobile);
    await phone.tap(find.textContaining('Send'));
    await phone.shot('a01-21-sign-in-refused', 'Send code without the two ticks');
    await phone.tap(find.byType(Checkbox).at(0));
    await phone.tap(find.byType(Checkbox).at(1));
    await phone.tap(find.text('Send code'));
    await phone.shot('a01-22-code', 'The code step');
    phone.outline();
    await phone.type(find.byType(TextField), '000000');
    await phone.tap(find.textContaining('Verify'));
    await phone.shot('a01-23-code-wrong', 'A wrong code');
    await phone.type(find.byType(TextField), await phone.codeFor(mobile));
    await phone.tap(find.textContaining('Verify'));
    await phone.settle();
    await phone.shot('a01-24-signed-in-results', 'Signed in: back on the results, with Call');
    phone.outline();
    await phone.tap(find.text('Havells Pacer ceiling fan 1200 mm'));
    await phone.tap(find.textContaining('Sri Balaji Electricals'));
    await phone.shot(
      'a01-25-shop-signed-in',
      'The shop signed in: Call, WhatsApp, Directions, Website',
    );
    phone.outline();
    await tester.dragUntilVisible(
      find.text('Report wrong info'),
      find.byType(Scrollable).first,
      const Offset(0, -300),
    );
    await phone.settle();
    await phone.tap(find.text('Report wrong info'));
    await phone.shot('a01-26-report', 'Report wrong info: what can be wrong');
    await phone.tap(find.text('The opening hours'));
    await phone.shot('a01-27-report-chosen', 'A reason chosen');
    await phone.tap(find.text('Send report'));
    await phone.shot('a01-28-report-sent', 'The report sent');
    phone.outline();
  });

  testWidgets('a guest looks at a home-visit service, a rental and a PG', (tester) async {
    final phone = Phone(tester);
    await phone.start();
    await phone.tap(find.text('Change area'));
    await phone.tap(find.textContaining('current location'));
    var searched = 'Product, service or shop';
    Future<void> search(String text) async {
      // The search box on Home and on the results is a button that opens the search screen.
      await phone.tap(find.text(searched));
      await phone.type(find.byType(TextField), text);
      await tester.testTextInput.receiveAction(TextInputAction.search);
      await phone.settle();
      searched = text;
    }

    await search('plumber');
    await phone.shot('a01-30-results-service', 'A home-visit service in the results');
    await phone.tap(find.text('Tap and pipe leak repair'));
    await phone.shot('a01-31-service', 'A home-visit service: who provides it, and no address');
    phone.outline();
    await tester.pageBack();
    await phone.settle();
    await search('scooter on rent');
    await phone.shot('a01-32-results-rental', 'Something on rent in the results');
    phone.outline();
    await search('pg');
    await phone.shot('a01-33-results-pg', 'A PG in the results');
    await phone.tap(find.textContaining('Green Nest PG').first);
    await phone.shot('a01-34-pg-shop', 'A PG: rooms, who can stay, call for the address');
    phone.outline();
    await tester.pageBack();
    await phone.settle();
    await search('xyzzy gadget');
    await phone.shot('a01-35-results-none', 'Nothing found');
    await search('best electrical shop');
    expect(find.textContaining('Showing results for “electrical shop”'), findsOneWidget);
    await phone.shot('a01-41-results-other-words', 'Nothing found: other words were searched');
  });

  testWidgets('a guest names a place while typing, and comes back to the home', (tester) async {
    final phone = Phone(tester);
    await phone.start();
    await phone.tap(find.text('Change area'));
    await phone.tap(find.textContaining('current location'));
    await phone.tap(find.text('Product, service or shop'));
    await phone.type(find.byType(TextField), 'havells fan');
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await phone.settle();
    await phone.tap(find.text('havells fan'));
    await phone.type(find.byType(TextField), 'plumber in jp nagar');
    await phone.shot('a01-36-typed-place', 'While typing: the place the words name');
    phone.outline();
    await phone.tap(find.text('Use my location instead'));
    tester.state<NavigatorState>(find.byType(Navigator).first).popUntil((route) => route.isFirst);
    await phone.settle();
    await phone.shot('a01-37-home-recent-searches', 'The home with the recent searches');
    phone.outline();
  });

  testWidgets('a guest outside Bengaluru', (tester) async {
    // Hosur, a town near enough that an area of the city is named.
    final phone = Phone(tester, latitude: 12.7409, longitude: 77.8253);
    await phone.start();
    await phone.tap(find.text('Change area'));
    await phone.tap(find.textContaining('current location'));
    await phone.shot('a01-38-outside-bengaluru', 'Outside Bengaluru: the nearest area served');
    phone.outline();
    await phone.tap(find.textContaining('Search near'));
    await phone.shot('a01-39-nearest-served', '"Search near …" pressed: that area is chosen');
    phone.outline();
  });

  testWidgets('the legal screen', (tester) async {
    final phone = Phone(tester);
    await phone.start();
    await tester.dragUntilVisible(
      find.text('Terms, privacy and grievances'),
      find.byType(Scrollable).first,
      const Offset(0, -300),
    );
    await phone.settle();
    await phone.tap(find.text('Terms, privacy and grievances'));
    await phone.shot('a01-40-legal', 'Legal: the Terms, the Privacy Notice, the Grievance Officer');
    phone.outline();
  });
}
