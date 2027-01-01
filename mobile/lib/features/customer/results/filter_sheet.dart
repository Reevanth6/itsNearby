import 'package:flutter/services.dart';
import 'package:material_ui/material_ui.dart';

import '../../../core/notice_text.dart';
import '../../../core/search/results_query.dart';
import '../../../core/search/search_values.dart';
import '../../../l10n/generated/app_localizations.dart';
import 'active_filters.dart';

/// What "Apply filters" chose; no radius is Auto.
typedef FilterChoice = ({int? radiusKm, SearchFilters filters, SearchSort sort});

/// What "Clear all" chooses.
const FilterChoice _noFilters = (
  radiusKm: null,
  filters: SearchFilters.none,
  sort: SearchSort.relevance,
);

/// The digits a price may have: 1 crore is 8 (01 §3.5).
const _priceDigits = '$maxPriceFilterInr'.length;

/// Opens the filter sheet for [query]; its choice once applied or cleared, null when closed without
/// either (ST-036 design §11).
Future<FilterChoice?> showFilterSheet(BuildContext context, ResultsQuery query) =>
    showModalBottomSheet<FilterChoice>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      showDragHandle: true,
      builder: (_) =>
          FilterSheet(radiusKm: query.radiusKm, filters: query.filters, sort: query.sort),
    );

/// LOC-03, SRCH-08 and 01 §3.5: distance, sort, price type, price range, rating, Open now and
/// Verified only. The sheet edits a draft; only "Apply filters" and "Clear all" search, and a price
/// the API would refuse keeps it open.
class FilterSheet extends StatefulWidget {
  const FilterSheet({super.key, required this.radiusKm, required this.filters, required this.sort});

  /// Null for Auto, which lets the search widen on its own; a chosen one stops it there (LOC-03.1).
  final int? radiusKm;
  final SearchFilters filters;
  final SearchSort sort;

  @override
  State<FilterSheet> createState() => _FilterSheetState();
}

class _FilterSheetState extends State<FilterSheet> {
  late int? _radiusKm = widget.radiusKm;
  late SearchSort _sort = widget.sort;
  late final Set<PriceType> _priceTypes = {...widget.filters.priceTypes};
  late final _minPrice = TextEditingController(text: _priceText(widget.filters.minPriceInr));
  late final _maxPrice = TextEditingController(text: _priceText(widget.filters.maxPriceInr));
  late int? _minRating = widget.filters.minRating;
  late bool _isVerifiedOnly = widget.filters.isVerifiedOnly;
  late bool _isOpenNowOnly = widget.filters.isOpenNowOnly;
  bool _isPriceInvalid = false;

  @override
  void dispose() {
    _minPrice.dispose();
    _maxPrice.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    return SingleChildScrollView(
      // The keyboard covers the price fields otherwise.
      padding: EdgeInsets.fromLTRB(16, 0, 16, 16 + MediaQuery.viewInsetsOf(context).bottom),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          ..._distanceAndOrder(strings),
          ..._price(strings),
          _Heading(strings.resultsRating),
          _choices([
            for (final rating in [null, ...searchMinRatings])
              (
                rating == null ? strings.resultsRatingAny : strings.resultsRatingMin(rating),
                _minRating == rating,
                () => setState(() => _minRating = rating),
              ),
          ]),
          _switch(strings.hoursOpenNow, _isOpenNowOnly, (isOn) => _isOpenNowOnly = isOn),
          _switch(strings.resultsVerifiedOnly, _isVerifiedOnly, (isOn) => _isVerifiedOnly = isOn),
          const SizedBox(height: 8),
          SizedBox(
            width: double.infinity,
            child: FilledButton(onPressed: _apply, child: Text(strings.resultsApplyFilters)),
          ),
          const SizedBox(height: 8),
          SizedBox(
            width: double.infinity,
            child: OutlinedButton(
              onPressed: () => Navigator.of(context).pop(_noFilters),
              child: Text(strings.resultsClearFilters),
            ),
          ),
        ],
      ),
    );
  }

  List<Widget> _distanceAndOrder(AppLocalizations strings) => [
    _Heading(strings.resultsRadius),
    _choices([
      for (final km in [null, ...searchRadiiKm])
        (
          km == null ? strings.resultsRadiusAuto : strings.resultsKm('$km'),
          _radiusKm == km,
          () => setState(() => _radiusKm = km),
        ),
    ]),
    _Heading(strings.resultsSort),
    _choices([
      for (final sort in SearchSort.values)
        (sortName(strings, sort), _sort == sort, () => setState(() => _sort = sort)),
    ]),
  ];

  List<Widget> _price(AppLocalizations strings) => [
    _Heading(strings.resultsPriceType),
    Wrap(
      spacing: 8,
      children: [
        for (final type in PriceType.values)
          FilterChip(
            label: Text(priceTypeName(strings, type)),
            selected: _priceTypes.contains(type),
            onSelected: (isChosen) =>
                setState(() => isChosen ? _priceTypes.add(type) : _priceTypes.remove(type)),
          ),
      ],
    ),
    _Heading(strings.resultsPrice),
    Row(
      children: [
        Expanded(child: _priceField(_minPrice, strings.resultsMinPrice)),
        const SizedBox(width: 16),
        Expanded(child: _priceField(_maxPrice, strings.resultsMaxPrice)),
      ],
    ),
    // A live region: read out as soon as Apply finds the price wrong (WCAG 4.1.3).
    if (_isPriceInvalid) NoticeText(strings.resultsPriceInvalid),
  ];

  Widget _switch(String title, bool isOn, ValueChanged<bool> change) => SwitchListTile(
    contentPadding: EdgeInsets.zero,
    title: Text(title),
    value: isOn,
    onChanged: (isNowOn) => setState(() => change(isNowOn)),
  );

  Widget _choices(List<(String, bool, VoidCallback)> options) => Wrap(
    spacing: 8,
    children: [
      for (final (label, isChosen, onChoose) in options)
        ChoiceChip(label: Text(label), selected: isChosen, onSelected: (_) => onChoose()),
    ],
  );

  Widget _priceField(TextEditingController controller, String label) => TextField(
    controller: controller,
    // The message is about the price as it was applied: a change makes it out of date.
    onChanged: (_) => setState(() => _isPriceInvalid = false),
    keyboardType: TextInputType.number,
    inputFormatters: [
      FilteringTextInputFormatter.digitsOnly,
      LengthLimitingTextInputFormatter(_priceDigits),
    ],
    decoration: InputDecoration(labelText: label, prefixText: '₹ '),
  );

  void _apply() {
    final filters = SearchFilters(
      // In the API's order, whatever order they were chosen in.
      priceTypes: [
        for (final type in PriceType.values)
          if (_priceTypes.contains(type)) type,
      ],
      minPriceInr: int.tryParse(_minPrice.text),
      maxPriceInr: int.tryParse(_maxPrice.text),
      minRating: _minRating,
      isVerifiedOnly: _isVerifiedOnly,
      isOpenNowOnly: _isOpenNowOnly,
    );
    if (!filters.hasValidPrice) {
      setState(() => _isPriceInvalid = true);
      return;
    }
    Navigator.of(context).pop<FilterChoice>((radiusKm: _radiusKm, filters: filters, sort: _sort));
  }
}

String _priceText(int? priceInr) => priceInr == null ? '' : '$priceInr';

class _Heading extends StatelessWidget {
  const _Heading(this.text);

  final String text;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.only(top: 16, bottom: 4),
    child: Semantics(
      header: true,
      child: Text(text, style: Theme.of(context).textTheme.titleSmall),
    ),
  );
}
