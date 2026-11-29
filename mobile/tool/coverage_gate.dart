// Fails when line or branch coverage in coverage/lcov.info is below the threshold, or when a file
// under lib/ is missing from the report (no test loads it, so lcov never sees it).
// Owner rule (2026-11-28): 100 %. Generated localization code is excluded (mobile/coverage-exclusions.md).
//
// Usage: flutter test --coverage --branch-coverage && dart run tool/coverage_gate.dart [threshold]
import 'dart:io';

const _excludedPathFragments = ['lib/l10n/generated/'];

void main(List<String> arguments) {
  final thresholdPercent = arguments.isEmpty ? 100.0 : double.parse(arguments.first);
  final report = File('coverage/lcov.info');
  if (!report.existsSync()) {
    stderr.writeln('coverage/lcov.info not found. Run: flutter test --coverage --branch-coverage');
    exit(2);
  }

  final totals = _readTotals(report);
  final unreportedFiles = _sourceFiles().difference(totals.reportedFiles).toList()..sort();

  stdout
    ..writeln('Lines covered:    ${totals.coveredLines} / ${totals.totalLines}')
    ..writeln('Branches covered: ${totals.coveredBranches} / ${totals.totalBranches}');
  for (final location in totals.uncovered) {
    stdout.writeln('  not covered: $location');
  }
  for (final file in unreportedFiles) {
    stdout.writeln('  not loaded by any test: $file');
  }

  final isBelowGate =
      unreportedFiles.isNotEmpty ||
      totals.linePercent < thresholdPercent ||
      totals.branchPercent < thresholdPercent;
  if (isBelowGate) {
    stderr.writeln('Coverage gate FAILED (threshold $thresholdPercent %).');
    exit(1);
  }
  stdout.writeln('Coverage gate passed (threshold $thresholdPercent %).');
}

bool _isExcluded(String path) => _excludedPathFragments.any(path.contains);

String _normalise(String path) => path.replaceAll(r'\', '/');

/// Every Dart file under lib/ that must appear in the report.
Set<String> _sourceFiles() =>
    Directory('lib')
        .listSync(recursive: true)
        .whereType<File>()
        .map((file) => _normalise(file.path))
        .where((path) => path.endsWith('.dart') && !_isExcluded(path))
        .toSet();

_CoverageTotals _readTotals(File report) {
  final totals = _CoverageTotals();
  String? currentFile;
  var isExcluded = false;

  for (final line in report.readAsLinesSync()) {
    if (line.startsWith('SF:')) {
      currentFile = _normalise(line.substring(3));
      isExcluded = _isExcluded(currentFile);
      if (!isExcluded) totals.reportedFiles.add(currentFile);
    } else if (isExcluded) {
      continue;
    } else if (line.startsWith('DA:')) {
      final parts = line.substring(3).split(',');
      totals.addLine(location: '$currentFile:${parts[0]}', isHit: int.parse(parts[1]) > 0);
    } else if (line.startsWith('BRDA:')) {
      final parts = line.substring(5).split(',');
      final isHit = parts[3] != '-' && int.parse(parts[3]) > 0;
      totals.addBranch(location: '$currentFile:${parts[0]} (branch)', isHit: isHit);
    }
  }
  return totals;
}

class _CoverageTotals {
  final Set<String> reportedFiles = {};
  final List<String> uncovered = [];
  int totalLines = 0;
  int coveredLines = 0;
  int totalBranches = 0;
  int coveredBranches = 0;

  void addLine({required String location, required bool isHit}) {
    totalLines++;
    if (isHit) {
      coveredLines++;
    } else {
      uncovered.add(location);
    }
  }

  void addBranch({required String location, required bool isHit}) {
    totalBranches++;
    if (isHit) {
      coveredBranches++;
    } else {
      uncovered.add(location);
    }
  }

  // Exact ratios: 99.99 % must not pass a 100 % gate. No lines or branches counts as fully covered.
  double get linePercent => totalLines == 0 ? 100 : coveredLines * 100 / totalLines;
  double get branchPercent => totalBranches == 0 ? 100 : coveredBranches * 100 / totalBranches;
}
