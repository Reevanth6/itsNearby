import 'package:dio/dio.dart';
import 'package:flutter/widgets.dart';

import 'fault_words.dart';

const _maxSteps = 10;
const _maxSeconds = 86400;

/// A failure older than this didn't cause what just happened.
const _failedCallAge = Duration(seconds: 60);
const _firstServerErrorStatus = 500;
const _correlationHeader = 'x-correlation-id';
final _oneUuid = RegExp(
  r'^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$',
  caseSensitive: false,
);

/// What happened before a fault (ST-088 design §9.3): the last ten screens and API calls, in memory
/// only, each by its name or template. Nothing leaves the phone unless something fails.
class FaultSteps {
  FaultSteps(this._now);

  final DateTime Function() _now;
  final _steps = <({String kind, String what, int? status, DateTime at})>[];
  ({String correlationId, DateTime at})? _failedCall;

  /// The page on top; null before the first, and while it is the app's home.
  Route<dynamic>? _page;
  String? _pageName;
  String _homeName = AppScreens.home;

  /// Grows by one with each [forget], so a call knows whether it began before it.
  int get session => _session;
  var _session = 0;

  /// The screen on top now.
  String get screen => _pageName ?? _homeName;

  /// A sign-out, or another account: the next report must hold nothing the last person did, nor
  /// lead to their calls (security M-5). Calls still under way add nothing when they end.
  void forget() {
    _session += 1;
    _steps.clear();
    _failedCall = null;
  }

  /// [page] is on top. The home has no name of its own: it is the customer's or the provider's.
  void onTop(PageRoute<dynamic> page) {
    // Back from a dialog or a sheet to the same page.
    if (identical(page, _page)) return;
    _page = page;
    final name = page.settings.name;
    _pageName = switch (name) {
      Navigator.defaultRouteName => null,
      _ => AppScreens.all.contains(name) ? name : unknownWord,
    };
    _note('page', screen);
  }

  /// The home is now [name]: the app's mode changed, which no route tells.
  void showHome(String name) {
    if (name == _homeName) return;
    _homeName = name;
    if (_pageName == null) _note('page', name);
  }

  /// A call that began in [session] ended with [status] (0: no answer).
  void called(String path, {required int status, required int session, String? correlationId}) {
    if (session != _session) return;
    _note('call', callTemplateOf(path), status);
    if (status >= _firstServerErrorStatus && _oneUuid.hasMatch(correlationId ?? '')) {
      _failedCall = (correlationId: correlationId!, at: _now());
    }
  }

  /// The steps as a report has them, oldest first.
  List<Map<String, Object>> toJson() {
    final now = _now();
    return [
      for (final (:kind, :what, :status, :at) in _steps)
        {
          'kind': kind,
          'what': what,
          'status': ?status,
          'secondsBefore': now.difference(at).inSeconds.clamp(0, _maxSeconds),
        },
    ];
  }

  /// The correlation id of a call that failed in the last minute, to find it in the API's log.
  String? get recentFailedCall => switch (_failedCall) {
    (:final correlationId, :final at) when _now().difference(at) <= _failedCallAge => correlationId,
    _ => null,
  };

  void _note(String kind, String what, [int? status]) {
    _steps.add((kind: kind, what: what, status: status, at: _now()));
    if (_steps.length > _maxSteps) _steps.removeAt(0);
  }
}

/// Runs [note], which must never fail what it only watches.
void _watch(void Function() note) {
  try {
    note();
  } on Object catch (error) {
    debugPrint('a fault step was not noted: ${error.runtimeType}');
  }
}

/// Notes the page on top. Dialogs and sheets are no pages: the screen beneath stays the screen.
class FaultPageObserver extends NavigatorObserver {
  FaultPageObserver(this._steps);

  final FaultSteps _steps;

  @override
  void didChangeTop(Route<dynamic> topRoute, Route<dynamic>? previousTopRoute) {
    if (topRoute is PageRoute) _watch(() => _steps.onTop(topRoute));
  }
}

/// Notes each call to our API and how it ended. The call always goes on, whatever happens here.
class FaultCallInterceptor extends Interceptor {
  FaultCallInterceptor(this._steps);

  final FaultSteps _steps;

  /// Where a call keeps the session it began in; never sent. Whoever puts a token on the call sets
  /// it then: Dio comes here a few turns later, and the account may have gone by then (security
  /// M-15).
  static const sessionKey = 'fault-session';

  @override
  void onRequest(RequestOptions options, RequestInterceptorHandler handler) {
    _watch(() => options.extra[sessionKey] ??= _steps.session);
    handler.next(options);
  }

  @override
  void onResponse(Response<dynamic> response, ResponseInterceptorHandler handler) {
    _watch(() => _note(response.requestOptions, response));
    handler.next(response);
  }

  @override
  void onError(DioException err, ErrorInterceptorHandler handler) {
    // One the app gave up (a newer search, another screen) is no step.
    if (err.type != DioExceptionType.cancel) _watch(() => _note(err.requestOptions, err.response));
    handler.next(err);
  }

  void _note(RequestOptions request, Response<dynamic>? response) => _steps.called(
    request.path,
    status: response?.statusCode ?? 0,
    session: request.extra[sessionKey] as int,
    correlationId: response?.headers.value(_correlationHeader),
  );
}
