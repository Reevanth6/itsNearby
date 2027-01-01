import 'dart:async';

import 'package:dio/dio.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:itsnearby/core/location/location.dart';
import 'package:itsnearby/core/search/results_query.dart';
import 'package:itsnearby/core/search/search_api.dart';
import 'package:itsnearby/core/search/search_values.dart';

import '../../support/test_app.dart';

// API-20.1 as the results screen asks it (ST-036 design §2, §4).

const _koramangala = GeoPoint(12.93526, 77.62449);

SearchRequest _request({ResultsQuery? query, String? cursor, String? token}) => SearchRequest(
  query: query ?? const ResultsQuery(text: 'bulb', origin: _koramangala),
  languageCode: 'kn',
  cursor: cursor,
  accessToken: token,
);

Future<SearchOutcome> _fetch(FakeHttpAdapter adapter, {SearchRequest? request}) =>
    fetchSearchPage(fakeDio(adapter), request ?? _request(), CancelToken());

FakeHttpAdapter _answering(Object? answer) => FakeHttpAdapter()..searchAnswer = (_) => answer;

void main() {
  group('what is asked', () {
    test('the text, the origin to 3 decimals, the language and a page of 20 (LOC-01.4)', () {
      expect(searchParametersOf(_request()), {
        'q': 'bulb',
        'lat': '12.935',
        'lon': '77.624',
        'lang': 'kn',
        'limit': '20',
      });
    });

    test("a category's results, a chosen radius and the next page's cursor", () {
      const query = ResultsQuery(
        text: '',
        category: SearchCategory(id: 'cat-1', name: 'Plumbing'),
        radiusKm: 10,
        origin: _koramangala,
      );

      expect(searchParametersOf(_request(query: query, cursor: 'next')), {
        'lat': '12.935',
        'lon': '77.624',
        'radiusKm': '10',
        'lang': 'kn',
        'categoryId': 'cat-1',
        'cursor': 'next',
        'limit': '20',
      });
    });

    test('filters, sort and the choice about the place go under their API names (01 §3.5)', () {
      const query = ResultsQuery(
        text: 'tap repair',
        filters: SearchFilters(
          priceTypes: [PriceType.fixed, PriceType.startingAt],
          minPriceInr: 100,
          maxPriceInr: 2500,
          minRating: 4,
          isVerifiedOnly: true,
          isOpenNowOnly: true,
        ),
        sort: SearchSort.priceLow,
        queryPlace: queryPlaceOff,
        origin: _koramangala,
      );

      expect(searchParametersOf(_request(query: query)), {
        'q': 'tap repair',
        'queryPlace': 'OFF',
        'lat': '12.935',
        'lon': '77.624',
        'lang': 'kn',
        'priceType': 'FIXED,STARTING_AT',
        'minPrice': '100',
        'maxPrice': '2500',
        'minRating': '4',
        'verifiedOnly': 'true',
        'openNow': 'true',
        'sort': 'PRICE_LOW',
        'limit': '20',
      });
    });

    test("a category's results never send the words' place choice (DEC-026 item 4)", () {
      const query = ResultsQuery(
        text: '',
        category: SearchCategory(id: 'cat-1', name: 'Plumbing'),
        queryPlace: queryPlaceOff,
        origin: _koramangala,
      );

      expect(searchParametersOf(_request(query: query)).containsKey('queryPlace'), isFalse);
    });

    test('no origin when none is known: the text may name a place (SRCH-03.1)', () {
      expect(searchParametersOf(_request(query: const ResultsQuery(text: 'bulb in Jayanagar'))), {
        'q': 'bulb in Jayanagar',
        'lang': 'kn',
        'limit': '20',
      });
    });

    test("a signed-in user's token goes with the search; a guest's sends none", () async {
      final adapter = FakeHttpAdapter();

      await _fetch(adapter, request: _request(token: 'access-1'));
      await _fetch(adapter);

      expect(adapter.requests.first.headers['Authorization'], 'Bearer access-1');
      // Only in the header: never in the URL, which proxies and server logs keep (ST-036 S-1).
      expect(adapter.requests.first.uri.toString(), isNot(contains('access-1')));
      expect(adapter.requests.last.headers.containsKey('Authorization'), isFalse);
      expect(adapter.requests.first.path, '/v1/search');
      expect(adapter.requests.first.receiveTimeout, searchTimeout);
    });
  });

  group('what the answer becomes', () {
    test('a page', () async {
      final outcome = await _fetch(FakeHttpAdapter());

      expect(outcome, isA<SearchAnswered>().having((a) => a.page.radiusKm, 'radius', 5));
    });

    test('an answer of another shape fails, with the reference', () async {
      final reported = collectReportedErrors();
      final adapter = _answering(
        const FakeResponse(
          200,
          {'items': <Object>[]},
          {
            'x-correlation-id': ['corr-1'],
          },
        ),
      );

      final outcome = await _fetch(adapter);

      expect(outcome, isA<SearchFailed>().having((f) => f.correlationId, 'id', 'corr-1'));
      expect(reported, hasLength(1));
    });

    test('503 is busy with its wait, never "no results" (DEC-025 item 2)', () async {
      final outcome = await _fetch(_answering(problem(503, 'search_busy', retryAfterSeconds: 7)));

      expect(outcome, isA<SearchBusy>().having((b) => b.retryAfter.inSeconds, 'wait', 7));
    });

    test('429 is rate limited; a missing or negative wait is 5 s, one over 10 minutes is cut '
        'to 10 (UX-ST-07)', () async {
      final named = await _fetch(_answering(problem(429, 'rate_limited', retryAfterSeconds: 65)));
      final missing = await _fetch(_answering(problem(429, 'rate_limited')));
      final negative = await _fetch(_answering(problem(503, 'busy', retryAfterSeconds: -3)));
      final hours = await _fetch(_answering(problem(503, 'busy', retryAfterSeconds: 7200)));

      expect((named as SearchRateLimited).retryAfter, const Duration(seconds: 65));
      expect((missing as SearchRateLimited).retryAfter, defaultRetryAfter);
      expect((negative as SearchBusy).retryAfter, defaultRetryAfter);
      expect((hours as SearchBusy).retryAfter, maxRetryAfter);
    });

    test('401 sign_in_required asks for sign-in (SRCH-X4)', () async {
      expect(
        await _fetch(_answering(problem(401, 'sign_in_required'))),
        isA<SearchSignInRequired>(),
      );
    });

    test('400 invalid_cursor: the cursor is too old (07 SR-5)', () async {
      expect(await _fetch(_answering(problem(400, 'invalid_cursor'))), isA<SearchInvalidCursor>());
    });

    test('400 validation_failed needs an origin only when none was sent (DEC-016)', () async {
      final reported = collectReportedErrors();
      final adapter = _answering(
        const FakeResponse(
          400,
          {'code': 'validation_failed'},
          {
            'x-correlation-id': ['corr-2'],
          },
        ),
      );

      final withoutOrigin = await _fetch(
        adapter,
        request: _request(query: const ResultsQuery(text: 'bulb')),
      );
      final withOrigin = await _fetch(adapter);

      expect(withoutOrigin, isA<SearchNeedsOrigin>());
      expect(withOrigin, isA<SearchFailed>().having((f) => f.correlationId, 'id', 'corr-2'));
      expect(reported, hasLength(1));
    });

    test('any other status fails and is reported (UX-ST-03)', () async {
      final reported = collectReportedErrors();

      final outcome = await _fetch(_answering(problem(401, 'unauthenticated')));

      expect(outcome, isA<SearchFailed>().having((f) => f.correlationId, 'id', isNull));
      expect(reported.single.exception.toString(), contains('unauthenticated'));
    });

    test('no connection is offline; a timeout is a failure, not offline (design §4)', () async {
      final offline = FakeHttpAdapter()
        ..searchAnswer = (request) =>
            throw DioException.connectionError(requestOptions: request, reason: 'no route');
      final timedOut = FakeHttpAdapter()
        ..searchAnswer = (request) =>
            throw DioException.receiveTimeout(timeout: searchTimeout, requestOptions: request);

      expect(await _fetch(offline), isA<SearchOffline>());
      expect(await _fetch(timedOut), isA<SearchFailed>());
    });

    test('a cancelled search is cancelled, never an error', () async {
      final answer = Completer<Object?>();
      final adapter = FakeHttpAdapter()..searchAnswer = (_) => answer.future;
      final cancelToken = CancelToken();

      final outcome = fetchSearchPage(fakeDio(adapter), _request(), cancelToken);
      await pumpEventQueue();
      cancelToken.cancel();

      expect(await outcome, isA<SearchCancelled>());
      answer.complete(emptySearchAnswer);
    });
  });
}
