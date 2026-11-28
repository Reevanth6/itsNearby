// Fails when line or branch coverage in coverage/lcov.info is below the threshold.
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

  final totals = _CoverageTotals();
  final uncovered = <String>[];
  String? currentFile;
  var isExcluded = false;

  for (final line in report.readAsLinesSync()) {
    if (line.startsWith('SF:')) {
      currentFile = line.substring(3).replaceAll(r'\', '/');
      isExcluded = _excludedPathFragments.any(currentFile.contains);
    } else if (isExcluded) {
      continue;
    } else if (line.startsWith('DA:')) {
      final parts = line.substring(3).split(',');
      final isHit = int.parse(parts[1]) > 0;
      totals.addLine(isHit: isHit);
      if (!isHit) uncovered.add('$currentFile:${parts[0]}');
    } else if (line.startsWith('BRDA:')) {
      final parts = line.substring(5).split(',');
      final isHit = parts[3] != '-' && int.parse(parts[3]) > 0;
      totals.addBranch(isHit: isHit);
      if (!isHit) uncovered.add('$currentFile:${parts[0]} (branch)');
    }
  }

  stdout
    ..writeln('Lines covered:    ${totals.coveredLines} / ${totals.totalLines}')
    ..writeln('Branches covered: ${totals.coveredBranches} / ${totals.totalBranches}');
  for (final location in uncovered) {
    stdout.writeln('  not covered: $location');
  }

  final isBelowGate =
      totals.linePercent < thresholdPercent || totals.branchPercent < thresholdPercent;
  if (isBelowGate) {
    stderr.writeln('Coverage gate FAILED (threshold $thresholdPercent %).');
    exit(1);
  }
  stdout.writeln('Coverage gate passed (threshold $thresholdPercent %).');
}

class _CoverageTotals {
  int totalLines = 0;
  int coveredLines = 0;
  int totalBranches = 0;
  int coveredBranches = 0;

  void addLine({required bool isHit}) {
    totalLines++;
    if (isHit) coveredLines++;
  }

  void addBranch({required bool isHit}) {
    totalBranches++;
    if (isHit) coveredBranches++;
  }

  // Exact ratios: 99.99 % must not pass a 100 % gate. No lines or branches counts as fully covered.
  double get linePercent => totalLines == 0 ? 100 : coveredLines * 100 / totalLines;
  double get branchPercent => totalBranches == 0 ? 100 : coveredBranches * 100 / totalBranches;
}
