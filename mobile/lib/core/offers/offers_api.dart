import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../api_answer.dart';
import '../api_client.dart';
import '../api_problem.dart';
import 'offer_reader.dart';
import 'public_offer.dart';

export 'public_offer.dart';

// The guest reads behind a business's list and an offer's page (ST-066 design §5). They hold
// nothing of who asks, so they go without a session, also for a signed-in user.

/// API-21.2 gives this many a page.
const offersPageSize = 20;

/// An offer, a category or a business's list, in a language: the API names things in it.
typedef OfferQuery = ({String id, String languageCode});

Future<T> _readAsGuest<T>(
  Dio api,
  String path,
  T Function(Map<String, dynamic> json) read,
  CancelToken cancelToken, {
  required String languageCode,
  Map<String, String> parameters = const {},
}) async {
  final Response<Object?> answer;
  try {
    answer = await api.get<Object?>(
      path,
      queryParameters: {'lang': languageCode, ...parameters},
      cancelToken: cancelToken,
    );
  } on DioException catch (error) {
    throw ApiProblem.fromDio(error);
  }
  return readAnswer(answer, read);
}

/// API-21.3. A 404 is an [ApiProblem] with status 404: not listed now, or never was.
final offerDetailProvider = FutureProvider.autoDispose.family<OfferDetail, OfferQuery>((
  ref,
  query,
) {
  final cancelToken = CancelToken();
  ref.onDispose(cancelToken.cancel);
  return _readAsGuest(
    ref.read(dioProvider),
    '/v1/offers/${Uri.encodeComponent(query.id)}',
    offerDetailOf,
    cancelToken,
    languageCode: query.languageCode,
  );
});

/// The category's name and labels, for an offer's details.
final offerCategoryProvider = FutureProvider.autoDispose.family<OfferCategory, OfferQuery>((
  ref,
  query,
) {
  final cancelToken = CancelToken();
  ref.onDispose(cancelToken.cancel);
  return _readAsGuest(
    ref.read(dioProvider),
    '/v1/categories/${Uri.encodeComponent(query.id)}',
    offerCategoryOf,
    cancelToken,
    languageCode: query.languageCode,
  );
});

enum MoreOffers {
  /// Nothing is asked for: there is more when the list has a cursor.
  idle,
  loading,
  failed,
}

/// A business's offers by title, as far as they are loaded.
class OffersList {
  const OffersList({required this.offers, required this.nextCursor, this.more = MoreOffers.idle});

  final List<PublicOffer> offers;
  final String? nextCursor;
  final MoreOffers more;
}

/// API-21.2, one page after another as the list is scrolled. [OfferQuery.id] is the branch's.
final branchOffersProvider = AsyncNotifierProvider.autoDispose
    .family<BranchOffersController, OffersList, OfferQuery>(BranchOffersController.new);

class BranchOffersController extends AsyncNotifier<OffersList> {
  BranchOffersController(this.query);

  final OfferQuery query;
  var _cancelToken = CancelToken();

  @override
  Future<OffersList> build() async {
    // Leaving the list cancels what is in flight (CS-41).
    final cancelToken = _cancelToken = CancelToken();
    ref.onDispose(cancelToken.cancel);
    final page = await _page(null);
    return OffersList(offers: page.offers, nextCursor: page.nextCursor);
  }

  /// Asks for the next page, once at a time; also after one that failed. A page that fails keeps
  /// the offers shown.
  Future<void> loadMore() async {
    final list = state.value;
    if (list == null || list.nextCursor == null || list.more == MoreOffers.loading) return;
    final cancelToken = _cancelToken;
    _show(list, MoreOffers.loading);
    OffersPage? page;
    try {
      page = await _page(list.nextCursor);
    } on ApiProblem {
      page = null;
    }
    // Left meanwhile: there is no list to add to.
    if (cancelToken.isCancelled) return;
    if (page == null) return _show(list, MoreOffers.failed);
    final known = {for (final offer in list.offers) offer.id};
    state = AsyncData(
      OffersList(
        // An offer renamed between two pages can come twice.
        offers: [
          ...list.offers,
          for (final offer in page.offers)
            if (known.add(offer.id)) offer,
        ],
        nextCursor: page.nextCursor,
      ),
    );
  }

  void _show(OffersList list, MoreOffers more) =>
      state = AsyncData(OffersList(offers: list.offers, nextCursor: list.nextCursor, more: more));

  Future<OffersPage> _page(String? cursor) => _readAsGuest(
    ref.read(dioProvider),
    '/v1/branches/${Uri.encodeComponent(query.id)}/offers',
    offersPageOf,
    _cancelToken,
    languageCode: query.languageCode,
    parameters: {'limit': '$offersPageSize', 'cursor': ?cursor},
  );
}
