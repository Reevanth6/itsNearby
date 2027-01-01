import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/look/labelled_field.dart';
import 'package:itsnearby/features/provider/claim/evidence_picker.dart';
import 'package:itsnearby/features/provider/today/today_providers.dart';
import 'package:material_ui/material_ui.dart';

import 'claim_evidence_support.dart';
import 'claim_test_support.dart';
import 'provider_fixtures.dart';

// SCR-MP-03's "Add more evidence" on an INFO_REQUESTED claim (ST-054 m3b; PO AC-m3.2; UX SCR-MP-03
// m3; design §9.8; security S-32): the form, and the file that reaches the claim.

const workPhotoLabel = 'Photo of your tools, or of you at work (only if you have no shop)';

final _gstin = find.descendant(
  of: find.widgetWithText(LabelledField, 'GSTIN (optional)'),
  matching: find.byType(TextField),
);

void main() {
  testWidgets('a file reaches the claim, and the claim is read again (AC-m3.2)', (tester) async {
    final opened = await openEvidence(tester);
    final readsBefore = claimReads(opened.app);
    await fillForm(tester);

    await chooseFile(tester);

    expect(opened.picker.asked, [EvidenceSource.files]);
    final put = opened.store.requests.single;
    expect(put.uri.host, 'localhost');
    expect(put.headers.containsKey('Authorization'), isFalse);
    expect(opened.store.bodies.single, pdf);
    final ticket = opened.app.api.requestsTo(uploadsPath).single;
    expect(ticket.headers['Idempotency-Key'], isNotNull);
    expect((ticket.data as Map)['rightsAttestation'], isTrue);
    expect(opened.app.api.requestsTo(evidencePath()).single.data, {
      'evidenceType': 'UTILITY_BILL',
      'mediaAssetId': 'media-1',
    });
    expect(line('Added'), findsOneWidget);
    expect(opened.cache.forgotten, [picked]);
    expect(claimReads(opened.app), readsBefore + 1);
    // The form starts again.
    expect(tester.widget<CheckboxListTile>(find.byType(CheckboxListTile)).value, isFalse);
  });

  testWidgets('the form says not to send an Aadhaar card (BUG-106)', (tester) async {
    await openEvidence(tester);

    expect(
      line(
        'Don\'t send an Aadhaar card. If another paper shows an Aadhaar number, cover the number '
        'before you take the photo or scan it.',
      ),
      findsOneWidget,
    );
  });

  testWidgets('nothing is picked until the type is chosen and the box ticked (S-32)', (
    tester,
  ) async {
    final opened = await openEvidence(tester);

    await chooseFile(tester);

    expect(line('Choose what the file is.'), findsOneWidget);
    expect(line('Tick the box to confirm you may share these files.'), findsOneWidget);
    expect(opened.picker.asked, isEmpty);
  });

  testWidgets('a chosen type without the box picks nothing (S-32)', (tester) async {
    final opened = await openEvidence(tester);
    await chooseType(tester, billType);

    await chooseFile(tester);

    expect(line('Tick the box to confirm you may share these files.'), findsOneWidget);
    expect(line('Choose what the file is.'), findsNothing);
    expect(opened.picker.asked, isEmpty);
  });

  testWidgets('nothing picked sends nothing', (tester) async {
    final opened = await openEvidence(tester);
    opened.picker.next = null;
    await fillForm(tester);

    await chooseFile(tester);

    expect(opened.app.api.requestsTo(uploadsPath), isEmpty);
  });

  testWidgets('a GSTIN goes with a GST certificate once it is right, in capitals', (tester) async {
    final opened = await openEvidence(tester);
    await fillForm(tester, type: 'GST certificate');
    await tester.enterText(_gstin, '29ABCDE1234F1Z');

    await chooseFile(tester);
    expect(line('Check the GSTIN: 15 letters and digits, as on the certificate.'), findsOneWidget);
    expect(opened.picker.asked, isEmpty);

    await tester.enterText(_gstin, '29abcde1234f1z5');
    await chooseFile(tester);

    expect(
      (opened.app.api.requestsTo(evidencePath()).single.data as Map)['reference'],
      '29ABCDE1234F1Z5',
    );
  });

  testWidgets('a GST certificate without a GSTIN goes without one', (tester) async {
    final opened = await openEvidence(tester);
    await fillForm(tester, type: 'GST certificate');

    await chooseFile(tester);

    expect(
      (opened.app.api.requestsTo(evidencePath()).single.data as Map).containsKey('reference'),
      isFalse,
    );
  });

  testWidgets('a storefront photo offers the camera first, then the photos', (tester) async {
    final opened = await openEvidence(tester);
    await fillForm(tester, type: 'Photo of your shop front (with the name board, if you have one)');

    expect(line('JPG or PNG, up to 10 MB.'), findsOneWidget);
    expect(find.widgetWithText(OutlinedButton, 'Choose a file'), findsNothing);
    final camera = tester.getTopLeft(find.widgetWithText(OutlinedButton, 'Take a photo'));
    final photos = tester.getTopLeft(find.widgetWithText(OutlinedButton, 'Choose a photo'));
    expect(camera.dy, photos.dy);
    expect(camera.dx, lessThan(photos.dx));

    await tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Choose a photo'));
    // The PDF fixture isn't a photo: refused on the phone.
    expect(opened.picker.asked, [EvidenceSource.photos]);
    expect(line('Use a JPG or PNG photo.'), findsOneWidget);
    expect(opened.app.api.requestsTo(uploadsPath), isEmpty);
  });

  testWidgets('a work photo is offered where the claim takes one, without other people or the home '
      '(ST-120)', (tester) async {
    final opened = await openEvidence(tester, photos: ['STOREFRONT_PHOTO', 'WORK_PHOTO']);
    await fillForm(tester, type: workPhotoLabel);

    expect(
      line(
        'JPG or PNG, up to 10 MB. Leave out other people, and anything that shows where you or a '
        'customer lives.',
      ),
      findsOneWidget,
    );
    expect(find.widgetWithText(OutlinedButton, 'Choose a photo'), findsOneWidget);
    expect(find.widgetWithText(OutlinedButton, 'Choose a file'), findsNothing);
    await tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Take a photo'));

    // The PDF fixture isn't a photo: refused on the phone.
    expect(opened.picker.asked, [EvidenceSource.camera]);
    expect(line('Use a JPG or PNG photo.'), findsOneWidget);
  });

  testWidgets('a work photo chosen before the shop was added is no choice any more (DEC-108)', (
    tester,
  ) async {
    final opened = await openEvidence(tester, photos: ['STOREFRONT_PHOTO', 'WORK_PHOTO']);
    await fillForm(tester, type: workPhotoLabel);
    opened.app.api.answers[claimPath()] = (_) => claimDetailJson(status: 'INFO_REQUESTED');
    opened.app.container.invalidate(claimProvider('claim-1'));
    await tester.pumpAndSettle();

    await chooseFile(tester);

    expect(line(workPhotoLabel), findsNothing);
    expect(line('Choose what the file is.'), findsOneWidget);
    expect(opened.picker.asked, isEmpty);
  });

  testWidgets('a claim on a shop takes no work photo (DEC-108)', (tester) async {
    await openEvidence(tester);
    await tapAndSettle(tester, find.byType(DropdownButton<String>));

    expect(line(billType), findsOneWidget, reason: 'the list is open');
    expect(line(workPhotoLabel), findsNothing);
  });

  testWidgets('a document offers the files first, then the camera', (tester) async {
    await openEvidence(tester);
    await fillForm(tester);

    expect(line('PDF, JPG or PNG, up to 10 MB.'), findsOneWidget);
    final files = tester.getTopLeft(find.widgetWithText(OutlinedButton, 'Choose a file'));
    final camera = tester.getTopLeft(find.widgetWithText(OutlinedButton, 'Take a photo'));
    expect(files.dy, camera.dy);
    expect(files.dx, lessThan(camera.dx));
    for (final label in ['Choose a file', 'Take a photo']) {
      expect(
        tester.getSize(find.widgetWithText(OutlinedButton, label)).height,
        greaterThanOrEqualTo(48),
      );
    }
  });

  testWidgets('a reply holding 5 new files takes no more', (tester) async {
    await openEvidence(
      tester,
      evidence: [
        for (var index = 0; index < 5; index++)
          evidenceJson(id: 'evidence-$index', createdAt: '2027-01-01T00:00:00Z'),
      ],
    );

    expect(line('5 of 5 files'), findsOneWidget);
    expect(
      line(
        'A reply holds at most 5 new files. '
        'To add another, remove one under “Your documents” below.',
      ),
      findsOneWidget,
    );
    expect(find.widgetWithText(OutlinedButton, 'Choose a file'), findsNothing);
  });
}
