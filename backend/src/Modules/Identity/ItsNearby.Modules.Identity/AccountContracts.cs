namespace ItsNearby.Modules.Identity;

/// <summary>API-10.8 request body: only the fields sent change.</summary>
public sealed record UpdateMeRequest(string? DisplayName, string? PreferredLocale);

/// <summary>API-10.9 PUT body.</summary>
public sealed record RecordConsentsRequest(IReadOnlyList<ConsentInput>? Consents);

public sealed record ConsentInput(string? Type, bool? Granted, string? PolicyVersion);

/// <summary>API-10.9 item: the latest decision per consent type.</summary>
public sealed record ConsentDto(string Type, bool Granted, string PolicyVersion, DateTimeOffset RecordedAt,
    bool IsCurrentVersion);

/// <summary>
/// API-10.9 200 body. Missing lists the required consents (ID-02.0) not granted for the current version, so the
/// client asks for them (sign-up, or re-consent after a policy change, LEG-04). CurrentVersions gives the version
/// to send back for each type.
/// </summary>
public sealed record ConsentsDto(IReadOnlyList<ConsentDto> Consents, IReadOnlyList<string> Missing,
    IReadOnlyDictionary<string, string> CurrentVersions);

/// <summary>
/// API-10.11 item: one signed-in device. Id is the refresh family, which stays the same across token refreshes,
/// so a device keeps its id in the list and DELETE signs out the whole device.
/// </summary>
public sealed record SessionDto(Guid Id, string ClientType, DateTimeOffset LastSeenAt, bool Current);

/// <summary>API-10.11 200 body.</summary>
public sealed record SessionsDto(IReadOnlyList<SessionDto> Items);

/// <summary>API-10.10 request body.</summary>
public sealed record DeletionRequestInput(string? Kind);

/// <summary>
/// API-10.10 202 body. RequestedAt is for "Deletion requested on {date}" (02 ID-05.1); DueBy is the 30-day
/// deadline (ID-05.1, OD-11 provisional). Blockers are informational, e.g. sole owner of a business (ID-05.2).
/// </summary>
public sealed record DeletionRequestDto(Guid Id, string Kind, string Status, DateTimeOffset RequestedAt,
    DateTimeOffset DueBy, IReadOnlyList<string> Blockers);
