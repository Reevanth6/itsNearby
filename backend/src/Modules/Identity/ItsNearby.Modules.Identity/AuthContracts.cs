namespace ItsNearby.Modules.Identity;

/// <summary>API-10.1 request body (03 §4).</summary>
public sealed record ChallengeRequest(string? Phone, string? Purpose, string? Channel, string? Locale)
{
    /// <summary>For STEP_UP: the one action the code will unlock (<c>StepUpPurposes.All</c>; ST-115, S-7).</summary>
    public string? StepUpPurpose { get; init; }
}

/// <summary>API-10.1 202 body.</summary>
public sealed record ChallengeCreated(Guid ChallengeId, DateTimeOffset ExpiresAt, DateTimeOffset ResendAvailableAt,
    string MaskedPhone);

/// <summary>API-10.2 202 body.</summary>
public sealed record ChallengeResent(DateTimeOffset ResendAvailableAt);

/// <summary>API-10.3 request body.</summary>
public sealed record VerifyRequest(Guid? ChallengeId, string? Code, string? DeviceId, string? ClientType);

/// <summary>API-10.6 request body.</summary>
public sealed record StepUpRequest(Guid? ChallengeId, string? Code, string? Purpose);

/// <summary>API-10.6 200 body; the client sends the token as X-Step-Up-Token on the one action it unlocks.</summary>
public sealed record StepUpGranted(string StepUpToken, DateTimeOffset ExpiresAt);

/// <summary>API-10.4 request body.</summary>
public sealed record RefreshRequest(string? RefreshToken);

/// <summary>API-10.5 request body (optional).</summary>
public sealed record LogoutRequest(bool? AllDevices)
{
    /// <summary>No body: this device only.</summary>
    public LogoutRequest() : this(AllDevices: null) { }
}

/// <summary>A role in MeDto (API-10.7). Explicit allowlist (ARC-02.5); filled from role assignments (ST-011).</summary>
public sealed record RoleDto(string Role, Guid? BusinessId, Guid? BranchId, IReadOnlyList<string> Permissions);

/// <summary>
/// MeDto (API-10.7): the phone only masked, never phone_e164 (ARC-02.5). <see cref="HasProviderOnboarding"/> is
/// ARC-07.7.1 (DEC-060 item 3): the user created an open draft or holds an open claim, so the apps open provider mode
/// for them too; which business or claim is never said here (security review ST-054).
/// </summary>
public sealed record MeDto(Guid Id, string PhoneMasked, string? DisplayName, string PreferredLocale,
    IReadOnlyList<RoleDto> Roles, bool HasProviderAccess, bool HasProviderOnboarding);

/// <summary>
/// API-10.3 and API-10.4 200 body. RefreshToken is null for web clients: theirs is in the refresh cookie (DEC-009).
/// </summary>
public sealed record SignedIn(string AccessToken, DateTimeOffset AccessExpiresAt, string? RefreshToken,
    DateTimeOffset RefreshExpiresAt, MeDto User, bool IsNewUser);

/// <summary>
/// Who is asking: the IP is used only for limits and stored as a keyed hash (DB-01.1); the correlation id
/// ties outbox events to the request (ARC-03.1).
/// </summary>
public sealed record RequestOrigin(string? IpAddress, string? DeviceId, string? UserAgent, Guid CorrelationId)
{
    /// <summary>The signed-in caller, when the request carries a valid access token (needed for STEP_UP).</summary>
    public SignedInSession? SignedIn { get; init; }
}
