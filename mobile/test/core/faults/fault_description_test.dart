import 'dart:async';
import 'dart:convert';
import 'dart:io';

import 'package:dio/dio.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_riverpod/misc.dart' show ProviderException;
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/api_problem.dart';
import 'package:itsnearby/core/faults/fault_description.dart';

// ST-088 design §9.2: what a fault says of itself, and that its message never does.

/// As Dart's ahead-of-time compiler prints it (tried 2026-12-31): no column, and once no line.
const _releaseStack = '''
#0      List.first (dart:core-patch/growable_array.dart:352)
#1      Reader.read (package:itsnearby/core/api_answer.dart)
#2      Reader.later.<anonymous closure> (package:itsnearby/core/profile/branch_profile.dart:18)
<asynchronous suspension>
#3      main (package:itsnearby/main.dart:4:9)
#4      other (package:dio/src/dio_mixin.dart:4)
#5      typed (package:itsnearby/core/98450_12345.dart:4)
#6      typed (package:itsnearby/other/ramesh.dart:4)
#7      far (package:itsnearby/core/session.dart:100000)
#8      none (package:itsnearby/core/session.dart:0)
''';

/// The type and problem [error] is told by, or null when it isn't told.
(String, String?)? _toldAs(Object error) {
  final fault = describeFault(error, null);
  return fault == null ? null : (fault.name, fault.problem);
}

Object _thrownBy(void Function() work) {
  try {
    work();
  } on Object catch (error) {
    return error;
  }
  throw StateError('nothing was thrown');
}

void main() {
  test('only places in our own code are told, with the line when there is one', () {
    final fault = describeFault(StateError('x'), StackTrace.fromString(_releaseStack))!;

    expect(fault.frames, [
      {'file': 'core/api_answer.dart'},
      {'file': 'core/profile/branch_profile.dart', 'line': 18},
      {'file': 'main.dart', 'line': 4},
      {'file': 'core/session.dart'},
      {'file': 'core/session.dart'},
    ]);
  });

  test('ten places at most, and none without a stack', () {
    final long = List.filled(12, '#0 a (package:itsnearby/main.dart:4)').join('\n');

    expect(describeFault(StateError('x'), StackTrace.fromString(long))!.frames, hasLength(10));
    expect(describeFault(StateError('x'), null)!.frames, isEmpty);
  });

  test("Dart's fixed words tell the kind of failure", () {
    final Object? nothing = int.tryParse('x');
    final Object number = int.parse('3');

    expect(_toldAs(_thrownBy(() => nothing!)), ('TypeError', 'null-check'));
    expect(_toldAs(_thrownBy(() => number as String)), ('TypeError', 'wrong-type'));
    expect(_toldAs(_OwnTypeError()), ('TypeError', null));
    expect(_toldAs(_thrownBy(() => <int>[].first)), ('StateError', 'no-element'));
    expect(_toldAs(_thrownBy(() => [1, 2].single)), ('StateError', 'too-many-elements'));
    expect(_toldAs(StateError('No element for Ramesh')), ('StateError', null));
  });

  test('every listed type by its name, a subtype before what it extends', () {
    final named = <Object, String>{
      _thrownBy(() => (3 as dynamic).foo()): 'NoSuchMethodError',
      FlutterError('x'): 'FlutterError',
      AssertionError('x'): 'AssertionError',
      IndexError.withLength(5, 2): 'RangeError',
      ArgumentError('x'): 'ArgumentError',
      UnsupportedError('x'): 'UnsupportedError',
      ConcurrentModificationError(): 'ConcurrentModificationError',
      const StackOverflowError(): 'StackOverflowError',
      const OutOfMemoryError(): 'OutOfMemoryError',
      const FormatException('x'): 'FormatException',
      TimeoutException('x'): 'TimeoutException',
      const FileSystemException('x'): 'FileSystemException',
      PlatformException(code: 'x'): 'PlatformException',
      MissingPluginException(): 'MissingPluginException',
      Exception('x'): 'other',
      StateError: 'other', // a type itself, as Share reports (share_button.dart)
    };

    for (final MapEntry(key: error, value: name) in named.entries) {
      expect(_toldAs(error), (name, null), reason: name);
    }
  });

  test("what went wrong outside the app isn't its fault (design §9.3)", () async {
    final request = RequestOptions(path: '/v1/search');
    for (final type in DioExceptionType.values) {
      final failed = DioException(requestOptions: request, type: type);
      expect(_toldAs(failed), isNull, reason: type.name);
    }
    expect(
      _toldAs(DioException(requestOptions: request, error: const SocketException('no network'))),
      isNull,
    );
    expect(_toldAs(ApiProblem.network), isNull);
    expect(_toldAs(const ApiProblem(500, 'internal')), isNull);

    // One provider reading another that failed: the first was told already.
    final broken = Provider<int>((ref) => throw StateError('x'));
    final reader = Provider<int>((ref) => ref.watch(broken));
    final container = ProviderContainer(retry: (_, _) => null);
    addTearDown(container.dispose);
    final read = _thrownBy(() => container.read(reader));
    expect(read, isA<ProviderException>());
    expect(_toldAs(read), isNull);
  });

  test("an answer that didn't read as what was asked for is told by its own type", () {
    final request = RequestOptions(path: '/v1/search');

    expect(_toldAs(DioException(requestOptions: request, error: const FormatException('Ramesh'))), (
      'FormatException',
      null,
    ));
    expect(_toldAs(DioException(requestOptions: request, error: StateError('No element'))), (
      'StateError',
      'no-element',
    ));
  });

  test('no message, path, address or value goes with it', () {
    final secrets = [
      const FormatException('Ramesh 98450 12345', 'refresh-token-1', 3),
      const FileSystemException('Ramesh', '/data/user/0/cache/aadhaar-ramesh.pdf'),
      PlatformException(code: 'Ramesh', message: 'refresh-token-1', details: 'Ramesh'),
      ArgumentError.value('Ramesh', 'Ramesh', 'Ramesh'),
      DioException(
        requestOptions: RequestOptions(path: 'https://store.test/evidence?X-Amz-Signature=Ramesh'),
        error: const FormatException('Ramesh', 'refresh-token-1'),
      ),
      Exception('Ramesh 98450 12345'),
    ];

    for (final error in secrets) {
      final text = jsonEncode(describeFault(error, StackTrace.current)!.toJson());
      for (final secret in ['Ramesh', 'ramesh', '98450', 'refresh', 'aadhaar', 'Amz']) {
        expect(text, isNot(contains(secret)), reason: '$error');
      }
    }
  });
}

class _OwnTypeError extends TypeError {
  @override
  String toString() => 'Ramesh is not a type';
}
