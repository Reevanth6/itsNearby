import 'dart:async';
import 'dart:typed_data';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/provider/evidence_store.dart';
import 'package:itsnearby/core/provider/pick_cache.dart';
import 'package:itsnearby/features/provider/claim/evidence_picker.dart';
import 'package:material_ui/material_ui.dart';

import '../../core/provider/evidence_fakes.dart';
import '../../support/test_app.dart';
import 'claim_test_support.dart';
import 'provider_fixtures.dart';
import 'today_test_support.dart';

// SCR-MP-03's "Add more evidence" as its tests open it (ST-054 m3b).

const uploadsPath = '/v1/media/uploads';
const completePath = '/v1/media/media-1/complete';
const mediaPath = '/v1/media/media-1';
String evidencePath() => '${claimPath()}/evidence';

const billType = "Electricity or water bill with the shop's address";
const picked = '/cache/0f8fad5b-d9cb-469f-a165-70867728950e/bill.pdf';

final pdf = Uint8List.fromList([...'%PDF-1.7\n'.codeUnits, ...List.filled(40, 0x20)]);

class FakeEvidencePicker implements EvidencePicker {
  final asked = <EvidenceSource>[];
  String? next = picked;

  @override
  Future<String?> pick(EvidenceSource source) async {
    asked.add(source);
    return next;
  }
}

typedef EvidenceApp = ({
  TodayApp app,
  FakeEvidencePicker picker,
  FakeStore store,
  FakePickCache cache,
});

Map<String, Object?> ticketJson() => {
  'mediaId': 'media-1',
  'upload': {
    'url': 'http://localhost:9000/evidence/media-1?sig=1',
    'method': 'PUT',
    'headers': {'Content-Type': 'application/pdf'},
    'expiresAt': todayNow.add(const Duration(minutes: 15)).toIso8601String(),
  },
};

/// SCR-MP-03 on an INFO_REQUESTED claim holding [evidence] and taking [photos], or as [answer]
/// gives it, with the media calls answered as a file that reaches the claim, unless [answers] says
/// otherwise.
Future<EvidenceApp> openEvidence(
  WidgetTester tester, {
  List<Map<String, Object?>> evidence = const [],
  List<String> photos = const ['STOREFRONT_PHOTO'],
  FutureOr<Object?> Function(RequestOptions request)? answer,
  Map<String, FutureOr<Object?> Function(RequestOptions request)> answers = const {},
}) async {
  final picker = FakeEvidencePicker();
  final store = FakeStore();
  final app = await openClaimScreen(
    tester,
    claim: claimDetailJson(status: 'INFO_REQUESTED', evidence: evidence, photos: photos),
    answer: answer,
    answers: {
      uploadsPath: (_) => ticketJson(),
      completePath: (_) => {'id': 'media-1', 'processingStatus': 'READY'},
      evidencePath(): (_) => evidenceJson(id: 'evidence-2'),
      ...answers,
    },
    overrides: [
      evidencePickerProvider.overrideWithValue(picker),
      evidenceStoreClientProvider.overrideWithValue(() => Dio()..httpClientAdapter = store),
    ],
  );
  // testContainer's own: the copies the screen reads and deletes.
  final cache = app.container.read(pickCacheProvider) as FakePickCache..files[picked] = pdf;
  return (app: app, picker: picker, store: store, cache: cache);
}

/// The type and the box, ready to pick.
Future<void> fillForm(WidgetTester tester, {String type = billType}) async {
  await chooseType(tester, type);
  await tapAndSettle(tester, find.byType(CheckboxListTile));
}

/// "What is this file?", then [type] in its list.
Future<void> chooseType(WidgetTester tester, String type) async {
  await tapAndSettle(tester, find.byType(DropdownButton<String>));
  // The list stands over the page, where the chosen one may be named too.
  await tester.tap(find.text(type).last);
  await tester.pumpAndSettle();
}

Future<void> chooseFile(WidgetTester tester) =>
    tapAndSettle(tester, find.widgetWithText(OutlinedButton, 'Choose a file'));

Finder line(String text) => find.text(text);

/// A tap's run, as far as it goes without a timer firing (the polls wait at least 1 s).
Future<void> runBriefly(WidgetTester tester) async {
  for (var step = 0; step < 20; step++) {
    await tester.pump(const Duration(milliseconds: 10));
  }
}
