import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/offers/offers_api.dart';

import '../../support/offers.dart';
import '../../support/test_app.dart';

// API-21.2, a page after another (ST-066 design §5): one request at a time, whoever asks and how
// often.

const _query = (id: 'branch-1', languageCode: 'en');

void main() {
  late FakeHttpAdapter adapter;
  late FutureOr<Object?> Function(RequestOptions request) answer;

  ProviderContainer start() {
    adapter = FakeHttpAdapter(respond: (request) => answer(request));
    final container = testContainer(adapter);
    addTearDown(container.dispose);
    container.listen(branchOffersProvider(_query), (_, _) {});
    return container;
  }

  test(
    'the next page is asked for once at a time, and not before the first or after the last',
    () async {
      final next = Completer<Object?>();
      answer = (request) => request.queryParameters['cursor'] == null
          ? {
              'items': [offerCard(1)],
              'nextCursor': 'c2',
            }
          : next.future;
      final container = start();
      final list = container.read(branchOffersProvider(_query).notifier);

      await list.loadMore();
      await container.read(branchOffersProvider(_query).future);
      expect(adapter.requests, hasLength(1), reason: 'the first page was still on its way');

      final asking = list.loadMore();
      await list.loadMore();
      expect(container.read(branchOffersProvider(_query)).value?.more, MoreOffers.loading);
      next.complete({
        'items': [offerCard(2)],
        'nextCursor': null,
      });
      await asking;
      expect(adapter.requests, hasLength(2));

      await list.loadMore();
      expect(adapter.requests, hasLength(2), reason: 'there is no more');
      final loaded = container.read(branchOffersProvider(_query)).requireValue;
      expect(loaded.offers, hasLength(2));
      expect(loaded.more, MoreOffers.idle);
    },
  );
}
