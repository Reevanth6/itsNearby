import 'dart:async';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/api_problem.dart';
import '../../../core/browser.dart';
import '../../../core/faults/fault_words.dart';
import '../../../core/look/brand_colors.dart';
import '../../../core/look/main_or_second_button.dart';
import '../../../core/profile/contact_links.dart';
import '../../../core/provider/provider_api.dart';
import '../../../core/provider/provider_models.dart';
import '../../../core/provider/shop_report.dart';
import '../../../l10n/generated/app_localizations.dart';
import '../hours/hours_screen.dart';
import 'shop_report_text.dart';
import 'today_providers.dart';

const _unauthorizedStatus = 401;

/// A report with the branch it is about, as the list names it.
typedef BranchReport = ({ShopReport report, BranchSummary branch});

/// The reports on the branches the caller sees; one on another waits for the list's next read.
List<BranchReport> branchReportsOf(List<ShopReport> reports, List<BranchSummary> branches) => [
  for (final report in reports)
    if (branches.where((branch) => branch.id == report.branchId).firstOrNull case final branch?)
      (report: report, branch: branch),
];

/// SCR-WP-16 on the phone, the part R0 needs (ST-071 design §6, DEC-093): what customers say is
/// wrong, first in "Needs your attention", with the way to change it and the two answers.
class ShopReportRow extends ConsumerStatefulWidget {
  const ShopReportRow({
    super.key,
    required this.business,
    required this.shown,
    required this.now,
    required this.isFirst,
  });

  final MyBusiness business;
  final BranchReport shown;
  final DateTime now;

  /// The first thing that needs an answer: its button is the page's amber one.
  final bool isFirst;

  @override
  ConsumerState<ShopReportRow> createState() => _ShopReportRowState();
}

class _ShopReportRowState extends ConsumerState<ShopReportRow> {
  var _isSending = false;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final (:report, :branch) = widget.shown;
    final languageCode = Localizations.localeOf(context).languageCode;
    final page = reportFixPage(widget.business.id, report);
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 8),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Text(
            reportSaidText(strings, report),
            style: const TextStyle(fontWeight: FontWeight.w700),
          ),
          Text(reportWhereText(strings, report, branch.nameIn(languageCode), widget.now)),
          if (report.currentPhone case final phone?) _CurrentPhone(phone: phone),
          const SizedBox(height: 8),
          MainOrSecondButton(
            isMain: widget.isFirst,
            onPressed: () => unawaited(_change(page)),
            child: Row(
              mainAxisAlignment: MainAxisAlignment.center,
              spacing: 8,
              children: [
                if (page != null) const Icon(Icons.open_in_new, size: 20),
                Flexible(
                  child: Text(
                    reportFixText(strings, report),
                    textAlign: TextAlign.center,
                    semanticsLabel: page == null
                        ? null
                        : strings.mpCommonOpensInBrowser(reportFixText(strings, report)),
                  ),
                ),
              ],
            ),
          ),
          const SizedBox(height: 8),
          _answers(strings, report),
          const SizedBox(height: 4),
          Text(reportDueText(strings, report, widget.now)),
        ],
      ),
    );
  }

  Widget _answers(AppLocalizations strings, ShopReport report) {
    Widget button(String label, ShopAnswer answer) => Expanded(
      child: OutlinedButton(
        style: OutlinedButton.styleFrom(
          minimumSize: const Size(48, 48),
          backgroundColor: BrandColors.of(context).card,
        ),
        onPressed: _isSending ? null : () => unawaited(_answer(answer)),
        child: Text(label, textAlign: TextAlign.center),
      ),
    );
    return Row(
      children: [
        button(strings.mpReportFixed, ShopAnswer.fixed),
        const SizedBox(width: 12),
        button(reportRightText(strings, report), ShopAnswer.right),
      ],
    );
  }

  Future<void> _change(Uri? page) => page == null
      ? Navigator.of(context).push(
          MaterialPageRoute<void>(
            settings: const RouteSettings(name: AppScreens.hours),
            builder: (_) => HoursScreen(business: widget.business, branch: widget.shown.branch),
          ),
        )
      : openInBrowser(context, page);

  /// Answered, or settled by someone else since: the list is read again and tells which are left.
  Future<void> _answer(ShopAnswer answer) async {
    // Taken first: an answer takes its own row away while this waits.
    final container = ProviderScope.containerOf(context, listen: false);
    final messenger = ScaffoldMessenger.of(context);
    final strings = AppLocalizations.of(context);
    setState(() => _isSending = true);
    final said = await _send(answer, strings);
    if (mounted) setState(() => _isSending = false);
    messenger.showSnackBar(SnackBar(content: Text(said)));
    if (said != strings.mpReportFailed) container.invalidate(shopReportsProvider);
  }

  Future<String> _send(ShopAnswer answer, AppLocalizations strings) async {
    try {
      await ref.read(providerApiProvider).answerShopReport(widget.shown.report, answer);
      return strings.mpReportSent;
    } on ApiProblem catch (problem) {
      final isUnsent = problem.mayHaveHappened || problem.status == _unauthorizedStatus;
      return isUnsent ? strings.mpReportFailed : strings.mpReportSettled;
    }
  }
}

class _CurrentPhone extends StatelessWidget {
  const _CurrentPhone({required this.phone});

  final String phone;

  @override
  Widget build(BuildContext context) {
    final isKnown = isDialable(phone);
    return Card(
      margin: const EdgeInsets.only(top: 8),
      color: Theme.of(context).colorScheme.surfaceContainerHighest,
      child: Padding(
        padding: const EdgeInsets.all(12),
        child: Text.rich(
          TextSpan(
            text: '${AppLocalizations.of(context).mpReportNow} ',
            children: [
              TextSpan(
                text: isKnown ? groupedNumber(phone) : phone,
                semanticsLabel: isKnown ? spokenNumber(phone) : null,
                style: const TextStyle(fontWeight: FontWeight.w700),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
