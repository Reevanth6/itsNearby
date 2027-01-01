import 'dart:math';

import 'package:dio/dio.dart';

import '../api_problem.dart';
import '../error_reporting.dart';
import '../location/location.dart';
import 'results_query.dart';
import 'search_page.dart';

// API-20.1 `GET /v1/search`, asked by the results screen's controller (ST-036 design §2, §4).

/// SRCH-X3: a page of the list.
const searchPageSize = 20;

/// A stalled search must not leave the list waiting (as the web).
const searchTimeout = Duration(seconds: 15);

/// The wait when a 503 or 429 names none (DEC-025 item 2: `Search:BusyRetryAfterSeconds`).
const defaultRetryAfter = Duration(seconds: 5);

/// The longest wait a refusal may name. Every limit in 03 §4.3 counts per minute; a longer
/// `Retry-After` (a proxy set up wrongly) would keep Try again off for hours, so it is cut to this.
const maxRetryAfter = Duration(minutes: 10);

const _searchPath = '/v1/search';
const _correlationHeader = 'x-correlation-id';
const _badRequestStatus = 400;
const _unauthorizedStatus = 401;
const _tooManyRequestsStatus = 429;
const _unavailableStatus = 503;

class SearchRequest {
  const SearchRequest({
    required this.query,
    required this.languageCode,
    this.cursor,
    this.limit = searchPageSize,
    this.accessToken,
  });

  final ResultsQuery query;
  final String languageCode;

  /// The previous page's `nextCursor`; null for the first page.
  final String? cursor;
  final int limit;

  /// A signed-in user's token, so the search goes into their history and may pass 200 results.
  final String? accessToken;
}

sealed class SearchOutcome {
  const SearchOutcome();
}

final class SearchAnswered extends SearchOutcome {
  const SearchAnswered(this.page, this.answer);

  final SearchPage page;

  /// The answer as the API sent it, which the first page keeps for offline (ST-036 design §12).
  final Map<String, dynamic> answer;
}

/// 503 (DEC-025 item 2): the search was refused, not empty.
final class SearchBusy extends SearchOutcome {
  const SearchBusy(this.retryAfter);

  final Duration retryAfter;
}

/// 429: the limit for this address (03 §4.3).
final class SearchRateLimited extends SearchOutcome {
  const SearchRateLimited(this.retryAfter);

  final Duration retryAfter;
}

/// 401 `sign_in_required`: a guest at 200 results (SRCH-X4), or an expired token.
final class SearchSignInRequired extends SearchOutcome {
  const SearchSignInRequired();
}

/// 400 `invalid_cursor`: the cursor is over 30 minutes old (07 SR-5).
final class SearchInvalidCursor extends SearchOutcome {
  const SearchInvalidCursor();
}

/// 400 `validation_failed` to a search sent without an origin: it needs one (DEC-016).
final class SearchNeedsOrigin extends SearchOutcome {
  const SearchNeedsOrigin();
}

/// No connection at all; a timeout is a [SearchFailed] (design §4).
final class SearchOffline extends SearchOutcome {
  const SearchOffline();
}

/// Cancelled because a newer search replaced it or the screen closed: never shown.
final class SearchCancelled extends SearchOutcome {
  const SearchCancelled();
}

/// Anything else: timed out, an error status, an answer of another shape.
final class SearchFailed extends SearchOutcome {
  const SearchFailed([this.correlationId]);

  final String? correlationId;
}

/// What the API is asked: the search, the origin to 3 decimals (LOC-01.4), the page and language.
Map<String, String> searchParametersOf(SearchRequest request) {
  final query = request.query;
  final origin = query.origin;
  final rounded = origin == null ? null : GeoPoint.rounded(origin.lat, origin.lon);
  final filters = query.filters;
  final hasWords = query.text.isNotEmpty;
  return {
    if (hasWords) 'q': query.text,
    // It belongs to the words: the API ignores it for a category's results (DEC-026 item 4).
    if (hasWords && query.queryPlace != null) 'queryPlace': query.queryPlace!,
    if (rounded != null) 'lat': '${rounded.lat}',
    if (rounded != null) 'lon': '${rounded.lon}',
    if (query.radiusKm != null) 'radiusKm': '${query.radiusKm}',
    'lang': request.languageCode,
    if (query.category != null) 'categoryId': query.category!.id,
    if (filters.priceTypes.isNotEmpty)
      'priceType': filters.priceTypes.map((type) => type.apiName).join(','),
    if (filters.minPriceInr != null) 'minPrice': '${filters.minPriceInr}',
    if (filters.maxPriceInr != null) 'maxPrice': '${filters.maxPriceInr}',
    if (filters.minRating != null) 'minRating': '${filters.minRating}',
    if (filters.isVerifiedOnly) 'verifiedOnly': 'true',
    if (filters.isOpenNowOnly) 'openNow': 'true',
    if (query.sort != SearchSort.relevance) 'sort': query.sort.apiName,
    if (request.cursor != null) 'cursor': request.cursor!,
    'limit': '${request.limit}',
  };
}

/// One page of a search, as an outcome: this never throws.
Future<SearchOutcome> fetchSearchPage(
  Dio api,
  SearchRequest request,
  CancelToken cancelToken,
) async {
  final Response<Object?> response;
  try {
    response = await api.get<Object?>(
      _searchPath,
      queryParameters: searchParametersOf(request),
      options: Options(
        receiveTimeout: searchTimeout,
        headers: {
          if (request.accessToken != null) 'Authorization': 'Bearer ${request.accessToken}',
        },
      ),
      cancelToken: cancelToken,
    );
  } on DioException catch (error) {
    return _outcomeOfFailure(error, hasOrigin: request.query.origin != null);
  }
  final answer = response.data;
  final page = searchPageOf(answer);
  // A page is read only from a JSON object.
  return page == null
      ? SearchFailed(response.headers.value(_correlationHeader))
      : SearchAnswered(page, answer! as Map<String, dynamic>);
}

SearchOutcome _outcomeOfFailure(DioException error, {required bool hasOrigin}) {
  if (error.type == DioExceptionType.cancel) return const SearchCancelled();
  if (error.type == DioExceptionType.connectionError) return const SearchOffline();
  final response = error.response;
  if (response == null) return const SearchFailed();
  final problem = ApiProblem.fromDio(error);
  final retryAfterSeconds = problem.retryAfterSeconds;
  final retryAfter = retryAfterSeconds == null || retryAfterSeconds < 0
      ? defaultRetryAfter
      : Duration(seconds: min(retryAfterSeconds, maxRetryAfter.inSeconds));
  return switch ((problem.status, problem.code)) {
    (_unavailableStatus, _) => SearchBusy(retryAfter),
    (_tooManyRequestsStatus, _) => SearchRateLimited(retryAfter),
    (_unauthorizedStatus, 'sign_in_required') => const SearchSignInRequired(),
    (_badRequestStatus, 'invalid_cursor') => const SearchInvalidCursor(),
    (_badRequestStatus, 'validation_failed') when !hasOrigin => const SearchNeedsOrigin(),
    _ => _failed(problem, response.headers.value(_correlationHeader)),
  };
}

SearchOutcome _failed(ApiProblem problem, String? correlationId) {
  reportError(problem, StackTrace.current, 'while searching');
  return SearchFailed(correlationId);
}
