part of 'session.dart';

/// The longest access-token lifetime believed from the answer's `Date` (the API issues 15
/// minutes, 05 §2). A longer or non-positive one means the `Date` is wrong (architect ST-043 §9).
const _longestBelievedLifetime = Duration(hours: 1);

/// API-10.1's purpose for a sign-in code (03 §4, OtpPurpose).
const _loginPurpose = 'LOGIN';

/// API-10.3's client types: both get the refresh token in the answer's body (DEC-009).
const _androidClient = 'ANDROID';
const _iosClient = 'IOS';

/// API-10.1's answer: what the code step needs.
class Challenge {
  const Challenge({
    required this.challengeId,
    required this.maskedPhone,
    required this.resendAvailableAt,
  });

  factory Challenge.fromJson(Map<String, dynamic> json) => Challenge(
    challengeId: json['challengeId'] as String,
    maskedPhone: json['maskedPhone'] as String,
    resendAvailableAt: DateTime.parse(json['resendAvailableAt'] as String),
  );

  final String challengeId;
  final String maskedPhone;

  /// When the API lets this code be sent again (its OD-05 configuration; never copied here).
  final DateTime resendAvailableAt;
}

/// The sign-in and consent calls (ID-02, ID-02.0), kept apart from the session and its tokens
/// (CS-10). They change the session only through the notifier's own locked steps.
extension SessionSignIn on SessionNotifier {
  /// API-10.1: send a sign-in code to +91 and the 10 digits; the message is in [languageCode].
  Future<Challenge> startChallenge(String mobile, String languageCode) async {
    final deviceId = await _store.deviceId();
    final answer = await _send(
      '/v1/auth/otp/challenges',
      data: {'phone': '+91$mobile', 'purpose': _loginPurpose, 'locale': languageCode},
      headers: {'X-Device-Id': deviceId},
    );
    return readAnswer(answer, Challenge.fromJson);
  }

  /// API-10.2: the same challenge's code again; the API picks the message language from
  /// Accept-Language. Returns when the next resend is allowed.
  Future<DateTime> resendChallenge(String challengeId, String languageCode) async {
    final answer = await _send(
      '/v1/auth/otp/challenges/${Uri.encodeComponent(challengeId)}/resend',
      headers: {'Accept-Language': languageCode},
    );
    return readAnswer(answer, (json) => DateTime.parse(json['resendAvailableAt'] as String));
  }

  /// API-10.3 as an Android or iOS client: the refresh token arrives in the answer and goes to the
  /// secure store; the access token stays in memory. The session lacks its consents until
  /// [recordRequiredConsents]: the pages behind the sign-in sheet go on as a guest's till then.
  Future<void> verifyCode(String challengeId, String code) async {
    final deviceId = await _store.deviceId();
    final answer = await _send(
      '/v1/auth/otp/verify',
      data: {
        'challengeId': challengeId,
        'code': code,
        'deviceId': deviceId,
        'clientType': defaultTargetPlatform == TargetPlatform.iOS ? _iosClient : _androidClient,
      },
      headers: {'X-Device-Id': deviceId},
    );
    final signedIn = _signedInFrom(answer, _now());
    await _exclusively(() => _adoptLocked(signedIn, fromCode: true));
  }

  /// API-10.9: record the consents the user just ticked, for the policy versions in force, but only
  /// those the account is missing (a returning user on the current versions adds no rows). Once
  /// they are recorded, a session that was missing them is a full one (ID-02.0).
  Future<void> recordRequiredConsents() async {
    final userId = _accountId;
    final (:missing, :versions) = await _consentsOfAccount();
    final toRecord = requiredConsents.where(missing.contains).toList();
    if (toRecord.isNotEmpty) {
      await _withToken(
        'PUT',
        '/v1/me/consents',
        data: {
          'consents': [
            for (final type in toRecord)
              {'type': type, 'granted': true, 'policyVersion': versions[type]},
          ],
        },
      );
    }
    await _exclusively(() async => _markConsentsLocked(userId, isComplete: true));
  }

  /// At start (design ST-043 §2.1): a stored session whose account lacks a required consent comes
  /// back as [ConsentsMissingSession], so its first signed-in action asks for them. When the read
  /// fails, the session stays as it is and the next start asks again.
  Future<void> _checkConsents() async {
    final userId = _accountId;
    try {
      final (:missing, versions: _) = await _consentsOfAccount();
      final isComplete = !requiredConsents.any(missing.contains);
      await _exclusively(() async => _markConsentsLocked(userId, isComplete: isComplete));
    } on ApiProblem {
      // Offline or failing: a 403 consent_required on a later call marks it then.
    }
  }

  /// API-10.9's read: the consents the account is missing, and the versions in force.
  Future<({List<dynamic> missing, Map<String, dynamic> versions})> _consentsOfAccount() async =>
      readAnswer(
        await _withToken('GET', '/v1/me/consents'),
        (json) => (
          missing: json['missing'] as List<dynamic>,
          versions: json['currentVersions'] as Map<String, dynamic>,
        ),
      );
}

/// API-10.3 or API-10.4's [answer], with the access token's deadline on this phone's clock: the
/// time it [arrivedAt] plus the lifetime the API gave (`accessExpiresAt` less the answer's `Date`),
/// so a phone clock set wrong doesn't matter (design ST-043 §2.2). Without a believable `Date`,
/// `accessExpiresAt` itself, compared with the phone's clock as before.
_SignedIn _signedInFrom(Response<Object?> answer, DateTime arrivedAt) => readAnswer(answer, (json) {
  final expiresAt = DateTime.parse(json['accessExpiresAt'] as String);
  final lifetime = _lifetimeOf(expiresAt, answer.headers.value('date'));
  return _SignedIn(
    (
      token: json['accessToken'] as String,
      deadline: lifetime == null ? expiresAt : arrivedAt.add(lifetime),
    ),
    json['refreshToken'] as String,
    SessionUser.fromJson(json['user'] as Map<String, dynamic>),
  );
});

/// `accessExpiresAt` less the answer's `Date`, or null when that isn't believable: no `Date`, one
/// that doesn't parse, or a lifetime that isn't positive or is over an hour (architect ST-043 §9).
Duration? _lifetimeOf(DateTime expiresAt, String? date) {
  final sentAt = parseHttpDate(date);
  if (sentAt == null) return null;
  final lifetime = expiresAt.difference(sentAt);
  if (lifetime <= Duration.zero || lifetime > _longestBelievedLifetime) return null;
  return lifetime;
}
