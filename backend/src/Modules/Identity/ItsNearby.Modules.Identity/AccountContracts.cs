using ItsNearby.Modules.Provider.Contracts;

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
/// API-10.11 item: one signed-in session family (in practice, one device). Id is the refresh family id, which stays
/// the same across token refreshes, so an entry keeps its id and DELETE signs the whole family out.
/// </summary>
public sealed record SessionDto(Guid Id, string ClientType, DateTimeOffset LastSeenAt, bool Current);

/// <summary>API-10.10 request body.</summary>
public sealed record DeletionRequestInput(string? Kind);

/// <summary>
/// API-10.10 202 body. RequestedAt is for "Deletion requested on {date}" (02 ID-05.1); DueBy is the 30-day deadline
/// (ID-05.1, OD-11 provisional). Blockers never stop the request: they name the businesses that lose their last
/// owner with a deletion (ID-05.2).
/// </summary>
public sealed record DeletionRequestDto(Guid Id, string Kind, string Status, DateTimeOffset RequestedAt,
    DateTimeOffset DueBy, IReadOnlyList<DeletionBlocker> Blockers);

/// <summary>A business that loses its last owner, and what happens to it (<c>ClosureOutcomes</c>).</summary>
public sealed record DeletionBlocker(string Code, Guid BusinessId, string Name, string Outcome)
{
    public const string SoleOwner = "SOLE_OWNER";
}

/// <summary>
/// One of the person's own requests (ST-115). <see cref="FileId"/>, the request's id as the download takes it, and
/// <see cref="ReadyUntil"/> only while a data file can be downloaded (DEC-008).
/// </summary>
public sealed record AccountRequestDto(string Kind, string Status, DateTimeOffset RequestedAt, Guid? FileId,
    DateTimeOffset? ReadyUntil);

public sealed record AccountRequestsDto(IReadOnlyList<AccountRequestDto> Items);

/// <summary>What closing the account does to the person's businesses, said before the code is asked for.</summary>
public sealed record AccountClosureDto(IReadOnlyList<ClosingBusiness> Businesses);
