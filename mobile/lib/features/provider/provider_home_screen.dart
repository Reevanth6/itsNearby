import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/app_mode.dart';

/// Provider mode (ARC-07.7): branches, offers, stock confirmation, live status, reviews, notifications.
class ProviderHomeScreen extends ConsumerWidget {
  const ProviderHomeScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return Scaffold(
      appBar: AppBar(
        title: const Text('Provider mode'),
        actions: [
          TextButton(
            onPressed: () => ref.read(appModeProvider.notifier).state = AppMode.customer,
            child: const Text('Customer mode'),
          ),
        ],
      ),
      body: ListView(
        children: const [
          ListTile(leading: Icon(Icons.store), title: Text('My branches')),
          ListTile(leading: Icon(Icons.inventory_2), title: Text('Offers and stock')),
          ListTile(leading: Icon(Icons.bolt), title: Text('Live status')),
          ListTile(leading: Icon(Icons.reviews), title: Text('Reviews')),
        ],
      ),
    );
  }
}
