import 'dart:async' show TimeoutException;
import 'dart:io' show FileSystemException;

import 'package:dio/dio.dart' show DioException, DioExceptionType;
import 'package:flutter/foundation.dart' show FlutterError;
import 'package:flutter/services.dart' show MissingPluginException, PlatformException;
import 'package:flutter_riverpod/misc.dart' show ProviderException;

import '../api_problem.dart';
import 'fault_words.dart';

/// What a fault says of itself (ST-088 design §9.2): its type, the kind of failure and the places
/// in our own code. **Never its message:** Dart's quote the text that didn't parse, which can be
/// what someone typed, and a plugin's can hold anything.
class FaultDescription {
  const FaultDescription(this.name, this.problem, this.frames);

  final String name;
  final String? problem;
  final List<Map<String, Object>> frames;

  Map<String, Object> toJson() => {'name': name, 'problem': ?problem, 'frames': frames};
}

const _maxFrames = 10;
const _maxLine = 99999;
const _maxFileDigits = 4;

/// A place in our code, as a stack names it: `(package:itsnearby/core/session.dart:88:7)`. A
/// release build prints no column, and sometimes no line.
final _ourPlace = RegExp(r'\(package:itsnearby/([^():\s]+)(?::(\d+))?(?::\d+)?\)');

/// As the API has it: a file of ours, from `lib/`.
final ourFile = RegExp(r'^(main|(core|features|l10n)(/[a-z0-9_]{1,40}){1,5})\.dart$');

/// [error] described, or null when it isn't a fault of the app's: no network, or an answer the API
/// gave with an error's status, which has alerts of its own (design §9.3).
FaultDescription? describeFault(Object error, StackTrace? stack) {
  final cause = _causeOf(error);
  if (cause == null) return null;
  return FaultDescription(_nameOf(cause), _problemOf(cause), _framesOf(stack));
}

Object? _causeOf(Object error) => switch (error) {
  // The provider that failed has been reported already; this is one that reads it.
  ApiProblem() || ProviderException() => null,
  // An answer that didn't read as what we asked for comes wrapped; its own type says more.
  DioException(type: DioExceptionType.unknown, error: final cause?)
      when cause is Error || cause is FormatException =>
    cause,
  DioException() => null,
  _ => error,
};

/// By `is`, not by the type's own text: a private subclass has another name. A subtype comes before
/// what it extends.
String _nameOf(Object error) => switch (error) {
  TypeError() => 'TypeError',
  NoSuchMethodError() => 'NoSuchMethodError',
  FlutterError() => 'FlutterError',
  AssertionError() => 'AssertionError',
  RangeError() => 'RangeError',
  ArgumentError() => 'ArgumentError',
  StateError() => 'StateError',
  UnsupportedError() => 'UnsupportedError',
  ConcurrentModificationError() => 'ConcurrentModificationError',
  StackOverflowError() => 'StackOverflowError',
  OutOfMemoryError() => 'OutOfMemoryError',
  FormatException() => 'FormatException',
  TimeoutException() => 'TimeoutException',
  FileSystemException() => 'FileSystemException',
  PlatformException() => 'PlatformException',
  MissingPluginException() => 'MissingPluginException',
  _ => otherName,
};

/// Dart's own fixed words for a failure, matched whole or by their fixed start; none of the message
/// goes with them.
String? _problemOf(Object error) => switch (error) {
  TypeError() => switch (error.toString()) {
    'Null check operator used on a null value' => 'null-check',
    final text when text.startsWith("type '") => 'wrong-type',
    _ => null,
  },
  StateError(message: 'No element') => 'no-element',
  StateError(message: 'Too many elements') => 'too-many-elements',
  _ => null,
};

List<Map<String, Object>> _framesOf(StackTrace? stack) => [
  for (final place in _ourPlace.allMatches('$stack'))
    if (_isOurFile(place[1]!)) {'file': place[1]!, 'line': ?_lineOf(place[2])},
].take(_maxFrames).toList();

bool _isOurFile(String file) =>
    ourFile.hasMatch(file) && file.replaceAll(RegExp(r'\D'), '').length <= _maxFileDigits;

int? _lineOf(String? digits) {
  final line = int.tryParse(digits ?? '');
  return line != null && line >= 1 && line <= _maxLine ? line : null;
}
