import 'dart:io';

import 'package:flutter/foundation.dart' show FlutterErrorDetails;
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/provider/pick_cache.dart';

import '../../support/test_app.dart';

// The pickers' copies in the app's cache (ST-054 m3b, design §9.8, security S-9; architect m3b
// review): only what the pickers name is deleted.

// A document's own name, as a picked copy's path holds it.
const billPath = '/cache/0f8fad5b-d9cb-469f-a165-70867728950e/Rent agreement Ravi.pdf';

void expectNoPath(FlutterErrorDetails reported) {
  final error = reported.exception as FileSystemException;
  expect(error.message, 'refused');
  expect(error.path, isEmpty);
  expect(error.toString(), isNot(contains('Ravi')));
}

void main() {
  late Directory cache;
  late PickCache pickCache;

  setUp(() async {
    cache = await Directory.systemTemp.createTemp('pick_cache_test');
    addTearDown(() async {
      if (await cache.exists()) await cache.delete(recursive: true);
    });
    pickCache = PickCache(() async => cache);
  });

  File fileIn(String relativePath) => File('${cache.path}${Platform.pathSeparator}$relativePath')
    ..createSync(recursive: true)
    ..writeAsStringSync('bytes');

  List<String> namesLeft() => [
    for (final entry in cache.listSync())
      entry.uri.pathSegments.lastWhere((part) => part.isNotEmpty),
  ]..sort();

  test("the sweep deletes each pick's copy and keeps everything else", () async {
    // file_selector and a gallery photo: {uuid}/{name}.
    fileIn('0f8fad5b-d9cb-469f-a165-70867728950e/bill.pdf');
    // The camera: File.createTempFile(uuid, ".jpg").
    fileIn('7c9e6679-7425-40de-944b-e07fc1f90ae7123456789.jpg');
    fileIn('7C9E6679-7425-40DE-944B-E07FC1F90AE8.PNG');
    fileIn('7c9e6679-7425-40de-944b-e07fc1f90ae9.jpeg');
    // The app's own and other libraries' files.
    fileIn('libCachedImageData/7c9e6679-7425-40de-944b-e07fc1f90ae7.jpg');
    fileIn('7c9e6679-7425-40de-944b-e07fc1f90ae7.pdf');
    fileIn('photo-7c9e6679-7425-40de-944b-e07fc1f90ae7.jpg');
    fileIn('not-a-uuid/bill.pdf');

    await pickCache.sweep();

    expect(namesLeft(), [
      '7c9e6679-7425-40de-944b-e07fc1f90ae7.pdf',
      'libCachedImageData',
      'not-a-uuid',
      'photo-7c9e6679-7425-40de-944b-e07fc1f90ae7.jpg',
    ]);
  });

  test('a cache that is not there is nothing to sweep', () async {
    await cache.delete(recursive: true);

    await pickCache.sweep();

    expect(await cache.exists(), isFalse);
  });

  test('a cache that cannot be read is reported without its path, never thrown (S-19)', () async {
    final reported = collectReportedErrors();
    final refused = PickCache(() async => throw const FileSystemException('refused', billPath));

    await refused.sweep();

    expect(reported.single.context.toString(), contains('sweeping picked files'));
    expectNoPath(reported.single);
  });

  test('a pick is read whole, unless it holds more than the limit', () async {
    final pick = fileIn('7c9e6679-7425-40de-944b-e07fc1f90ae7.jpg');

    expect(await pickCache.read(pick.path, maxBytes: 5), 'bytes'.codeUnits);
    expect(await pickCache.read(pick.path, maxBytes: 4), isNull);
  });

  test("forgetting a pick deletes its copy, and its directory when it is the picker's", () async {
    final inDirectory = fileIn('0f8fad5b-d9cb-469f-a165-70867728950e/bill.pdf');
    final camera = fileIn('7c9e6679-7425-40de-944b-e07fc1f90ae7123.jpg');

    await pickCache.forget(inDirectory.path);
    await pickCache.forget(camera.path);
    // Twice: already gone is nothing to report.
    await pickCache.forget(camera.path);
    await pickCache.forget(inDirectory.path);

    expect(namesLeft(), isEmpty);
  });

  test("a path that isn't a pick's copy in the cache is left alone", () async {
    final reported = collectReportedErrors();
    fileIn('0f8fad5b-d9cb-469f-a165-70867728950e/bill.pdf');
    final mine = fileIn('libCachedImageData/7c9e6679-7425-40de-944b-e07fc1f90ae7.jpg');
    final named = fileIn('report.jpg');
    final deeper = fileIn('0f8fad5b-d9cb-469f-a165-70867728950e/inner/bill.pdf');
    final outside = await Directory.systemTemp.createTemp('pick_cache_outside');
    addTearDown(() => outside.delete(recursive: true));
    final elsewhere = File(
      '${outside.path}${Platform.pathSeparator}'
      '7c9e6679-7425-40de-944b-e07fc1f90ae7.jpg',
    )..writeAsStringSync('bytes');

    for (final file in [mine, named, deeper, elsewhere]) {
      await pickCache.forget(file.path);
    }

    expect([
      for (final file in [mine, named, deeper, elsewhere]) file.existsSync(),
    ], everyElement(isTrue));
    expect(reported, isEmpty);
  });

  test('a cache not found while forgetting is reported without its path, never thrown', () async {
    final reported = collectReportedErrors();
    final refused = PickCache(() async => throw const FileSystemException('refused', billPath));

    await refused.forget(fileIn('7c9e6679-7425-40de-944b-e07fc1f90ae7.jpg').path);

    expect(reported.single.context.toString(), contains('deleting a picked file'));
    expectNoPath(reported.single);
  });

  test('an error that is not a file error is reported as it is', () async {
    final reported = collectReportedErrors();
    final refused = PickCache(() async => throw const FormatException('odd'));

    await refused.sweep();

    expect(reported.single.exception, isA<FormatException>());
  });
}
