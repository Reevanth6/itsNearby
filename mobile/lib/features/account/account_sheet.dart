import 'package:material_ui/material_ui.dart';

import '../../l10n/generated/app_localizations.dart';

/// What the account sheet offers.
enum AccountAction {
  businessMode,
  customerMode,
  listBusiness,
  yourData,
  legal,
  signOut,
  signOutEverywhere,
}

/// "Your account", a sheet over the page (ST-097, UX-56): [modeAction] is the way to the other mode
/// or to "List your business". What was chosen; null when closed without a choice.
Future<AccountAction?> showAccountSheet(BuildContext context, AccountAction modeAction) =>
    showModalBottomSheet<AccountAction>(
      context: context,
      isScrollControlled: true,
      useSafeArea: true,
      showDragHandle: true,
      builder: (_) => _AccountSheet(modeAction: modeAction),
    );

class _AccountSheet extends StatelessWidget {
  const _AccountSheet({required this.modeAction});

  final AccountAction modeAction;

  @override
  Widget build(BuildContext context) => SafeArea(
    top: false,
    child: SingleChildScrollView(
      padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
      child: Column(
        mainAxisSize: MainAxisSize.min,
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          Semantics(
            header: true,
            child: Text(
              AppLocalizations.of(context).accountTitle,
              style: Theme.of(context).textTheme.titleMedium,
            ),
          ),
          const SizedBox(height: 12),
          _Group([modeAction, AccountAction.yourData, AccountAction.legal]),
          const SizedBox(height: 12),
          const _Group([AccountAction.signOut, AccountAction.signOutEverywhere]),
        ],
      ),
    ),
  );
}

/// Rows in one card, with a line between them.
class _Group extends StatelessWidget {
  const _Group(this.actions);

  final List<AccountAction> actions;

  @override
  Widget build(BuildContext context) => Card(
    margin: EdgeInsets.zero,
    clipBehavior: Clip.antiAlias,
    child: Column(
      children: ListTile.divideTiles(
        context: context,
        tiles: [for (final action in actions) _ActionRow(action)],
      ).toList(),
    ),
  );
}

class _ActionRow extends StatelessWidget {
  const _ActionRow(this.action);

  final AccountAction action;

  @override
  Widget build(BuildContext context) {
    final strings = AppLocalizations.of(context);
    final (:title, :icon, :trailing) = _lookOf(strings);
    return ListTile(
      minTileHeight: 56,
      leading: icon == null ? null : Icon(icon),
      title: Text(title, style: Theme.of(context).textTheme.labelLarge),
      subtitle: action == AccountAction.yourData ? Text(strings.accountYourDataHint) : null,
      trailing: trailing == null ? null : Icon(trailing),
      onTap: () => Navigator.pop(context, action),
    );
  }

  /// A page of the app has an arrow; one that opens the website has the sign for that.
  ({String title, IconData? icon, IconData? trailing}) _lookOf(AppLocalizations strings) =>
      switch (action) {
        AccountAction.businessMode => (
          title: strings.switchToBusinessMode,
          icon: Icons.storefront_outlined,
          trailing: Icons.chevron_right,
        ),
        AccountAction.customerMode => (
          title: strings.customerMode,
          icon: Icons.search,
          trailing: Icons.chevron_right,
        ),
        AccountAction.listBusiness => (
          title: strings.listYourBusiness,
          icon: Icons.storefront_outlined,
          trailing: Icons.open_in_new,
        ),
        AccountAction.yourData => (
          title: strings.accountYourData,
          icon: Icons.description_outlined,
          trailing: Icons.open_in_new,
        ),
        AccountAction.legal => (
          title: strings.legalLink,
          icon: Icons.lock_outline,
          trailing: Icons.chevron_right,
        ),
        AccountAction.signOut => (title: strings.signOut, icon: null, trailing: null),
        AccountAction.signOutEverywhere => (
          title: strings.signOutEverywhere,
          icon: null,
          trailing: null,
        ),
      };
}
