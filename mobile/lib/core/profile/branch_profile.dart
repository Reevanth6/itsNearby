import 'package:dio/dio.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../api_answer.dart';
import '../api_client.dart';
import '../api_problem.dart';
import '../session.dart';
import 'public_branch.dart';
import 'public_branch_reader.dart';

export 'public_branch.dart';

/// A profile in a language: the API names categories and hours' notes in it.
typedef BranchProfileQuery = ({String branchId, String languageCode});

/// API-21.1 `GET /v1/branches/{id}` for the profile screen (design ST-043 §3). A signed-in user
/// with the consents reads with the session, so the contacts come in the same answer (API-21.0);
/// anyone else as a guest.
///
/// It reads again when who reads changes (sign-in, sign-out, another user), never on a token
/// refresh. Leaving the screen, or a new read, cancels the one in flight (architect §9, CS-41).
/// A 404 is an [ApiProblem] with status 404: the branch is not public, or never was.
final branchProfileProvider = FutureProvider.autoDispose.family<PublicBranch, BranchProfileQuery>((
  ref,
  query,
) {
  final viewerId = ref.watch(
    sessionProvider.select((session) => session is SignedInSession ? session.user.id : null),
  );
  final cancelToken = CancelToken();
  ref.onDispose(cancelToken.cancel);
  final path = '/v1/branches/${Uri.encodeComponent(query.branchId)}';
  final parameters = {'lang': query.languageCode};
  if (viewerId != null) {
    return ref
        .read(sessionProvider.notifier)
        .readSignedIn(path, publicBranchOf, queryParameters: parameters, cancelToken: cancelToken);
  }
  return _readAsGuest(ref.read(dioProvider), path, parameters, cancelToken);
});

Future<PublicBranch> _readAsGuest(
  Dio api,
  String path,
  Map<String, String> parameters,
  CancelToken cancelToken,
) async {
  final Response<Object?> answer;
  try {
    answer = await api.get<Object?>(path, queryParameters: parameters, cancelToken: cancelToken);
  } on DioException catch (error) {
    throw ApiProblem.fromDio(error);
  }
  return readAnswer(answer, publicBranchOf);
}
