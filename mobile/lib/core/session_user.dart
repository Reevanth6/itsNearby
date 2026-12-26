// Who the session is (ID-02): what the screens read of it. The session itself is session.dart.

/// Who uses the app (SCR-MC-15). Unknown until the stored session has been checked at start, so a
/// returning user never sees "Sign in" flash first.
sealed class Session {
  const Session();

  /// The account behind the session, also one still missing consents; null for a guest.
  SessionUser? get account => switch (this) {
    SignedInSession(:final user) || ConsentsMissingSession(:final user) => user,
    UnknownSession() || GuestSession() => null,
  };
}

final class UnknownSession extends Session {
  const UnknownSession();
}

final class GuestSession extends Session {
  const GuestSession();
}

final class SignedInSession extends Session {
  const SignedInSession(this.user);

  final SessionUser user;
}

/// Signed in, but the account lacks a consent ID-02.0 requires (the app ended between the code and
/// the consents, or a policy version changed). The API answers it as a guest, so the app does too,
/// and its first signed-in action asks for the consents again (design ST-043 §2.1, DEC-006).
final class ConsentsMissingSession extends Session {
  const ConsentsMissingSession(this.user);

  final SessionUser user;
}

/// The signed-in user (MeDto, API-10.7): the phone only masked (ARC-02.5).
class SessionUser {
  const SessionUser({
    required this.id,
    required this.phoneMasked,
    required this.preferredLocale,
    required this.hasProviderAccess,
    this.hasProviderOnboarding = false,
    this.displayName,
  });

  factory SessionUser.fromJson(Map<String, dynamic> json) => SessionUser(
    id: json['id'] as String,
    phoneMasked: json['phoneMasked'] as String,
    displayName: json['displayName'] as String?,
    preferredLocale: json['preferredLocale'] as String,
    hasProviderAccess: json['hasProviderAccess'] as bool,
    // ST-054 backend (DEC-060 item 3); an API from before it sends none, which is false.
    hasProviderOnboarding: json['hasProviderOnboarding'] as bool? ?? false,
  );

  final String id;
  final String phoneMasked;
  final String? displayName;
  final String preferredLocale;

  /// Holds a provider role, so the app offers provider mode (ARC-07.7).
  final bool hasProviderAccess;

  /// Created a draft business or holds an open claim, so the app offers provider mode too
  /// (ARC-07.7.1, DEC-060 item 3). Which business or claim is never said here.
  final bool hasProviderOnboarding;
}
