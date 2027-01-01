import 'dart:io';

import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/faults/fault_description.dart';
import 'package:itsnearby/core/faults/fault_words.dart';

// ST-088 design §9.2: the API refuses a report with a word it doesn't know, and a refused report is
// a fault nobody hears of. So every word here is in the API's lists (AndroidErrorRules), and every
// page and call of the app has one.

const _analytics = '../backend/src/Modules/Analytics/ItsNearby.Modules.Analytics';

/// A checkout on Windows may have given the file Windows's line ends.
String _read(File file) => file.readAsStringSync().replaceAll('\r\n', '\n');

final _rules = _read(File('$_analytics/AndroidErrors.cs'));

Set<String> _wordsIn(String text, String quote) => {
  for (final word in RegExp('$quote([^$quote]+)$quote').allMatches(text)) word[1]!,
};

/// The API's list, without its own word for anything else.
Set<String> _known(String list) =>
    _wordsIn(RegExp('> $list = Set\\(([^;]+)\\);').firstMatch(_rules)![1]!, '"');

Iterable<File> _sources() =>
    Directory('lib')
        .listSync(recursive: true)
        .whereType<File>()
        .where((file) => file.path.endsWith('.dart') && !file.path.contains('generated'));

String _between(String text, String start, String end) {
  final from = text.indexOf(start);
  return text.substring(from, text.indexOf(end, from));
}

void main() {
  final description = _read(File('lib/core/faults/fault_description.dart'));

  test('the kinds', () {
    final exits = _read(File('lib/core/faults/app_exits.dart'));

    expect({for (final kind in FaultKind.values) kind.word}, _known('CodeKinds'));
    expect(_wordsIn(_between(exits, 'const _kinds', '}'), "'"), _known('ExitKinds'));
  });

  test('the types and the kinds of failure', () {
    final names = _between(description, 'String _nameOf', '};');
    final problems = RegExp("(?:=>|\\?) '([a-z-]+)'")
        .allMatches(_between(description, 'String? _problemOf', '};\n\nList'));

    expect({for (final name in RegExp("=> '(\\w+)'").allMatches(names)) name[1]!}, _known('Names'));
    expect({for (final problem in problems) problem[1]!}, _known('Problems'));
    expect(_rules, contains('ClientErrorRules.Other);'));
    expect(otherName, 'other');
  });

  test("the screens, and the shape of a file's name", () {
    expect(AppScreens.all, _known('Screens'));
    final shape = RegExp(r'"\^(\(main.+)\\z"').firstMatch(_rules)![1];
    expect(ourFile.pattern, '^$shape\$');
  });

  test('the folders of the app, so that a place of ours is never unknown', () {
    final folders = {
      for (final file in Directory('lib').listSync(recursive: true).whereType<File>())
        if (file.path.endsWith('.dart')) file.parent.path.replaceAll(r'\', '/'),
    };

    // An older version's folder stays on the API's list, so it may have more.
    expect(
      _known('Folders'),
      containsAll({
        for (final folder in folders)
          if (folder != 'lib') folder.replaceFirst('lib/', ''),
      }),
    );
  });

  test('Android answers only with what the channel can send', () {
    // Kotlin's Unit can't be: Dart then hears of a failure, after the work was done.
    final native = [
      for (final file in Directory('android/app/src/main/kotlin').listSync(recursive: true))
        if (file is File) _read(file),
    ].join();
    final answers = RegExp(r'result\.success\((\w+)').allMatches(native).toList();

    expect(answers, hasLength(4));
    for (final answer in answers.where((answer) => answer[1] != 'null')) {
      expect(native, matches(RegExp('fun ${answer[1]}\\([^)]*\\): (Int|Map<String, Any>) ')));
    }
  });

  test('every page says which screen it is', () {
    var pages = 0;
    for (final file in _sources()) {
      final source = _read(file);
      for (final page in RegExp(r'\w*PageRoute(?:<\w+>)?\(').allMatches(source)) {
        pages += 1;
        expect(
          source.substring(page.end).trimLeft(),
          startsWith('settings: const RouteSettings(name: AppScreens.'),
          reason: file.path,
        );
      }
    }
    expect(pages, greaterThan(15));
  });

  test('every call the app makes has its template, and no other is listed', () {
    final called = <String>{};
    for (final file in _sources().where((file) => !file.path.contains('faults'))) {
      final source = _read(file);
      // `_claimPath(…) => '/v1/…'` and `_searchPath = '/v1/…'`, which other paths build on.
      final named = <String, String>{};
      String templateOf(String path) => path
          .replaceAllMapped(RegExp(r'\$\{(_\w+Path)\([^)]*\)\}|\$(_\w+Path)'), (name) {
            return named[name[1] ?? name[2]]!;
          })
          .replaceAll(RegExp(r'\$\{[^}]*\}|\$\w+'), '{id}');
      for (final name in RegExp(
        r"(_\w+Path)(?:\([^)]*\)\s*=>|\s*=)\s*'([^']+)'",
      ).allMatches(source)) {
        if (name[2]!.startsWith('/v1/') || name[2]!.startsWith(r'${_')) {
          named[name[1]!] = templateOf(name[2]!);
        }
      }
      for (final path in RegExp(
        r"'((?:/v1/|\$\{_\w+Path\(|\$_\w+Path)[^']*)'",
      ).allMatches(source)) {
        final names = RegExp(r'_\w+Path').allMatches(path[1]!).map((name) => name[0]);
        if (names.every(named.containsKey)) called.add(templateOf(path[1]!));
      }
    }

    // The path a branch's own calls start with, which nothing calls by itself.
    expect(called.difference({'/v1/provider/branches/{id}'}), callTemplates);
  });
}
