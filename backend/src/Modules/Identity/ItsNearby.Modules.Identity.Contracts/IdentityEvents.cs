namespace ItsNearby.Modules.Identity.Contracts;

/// <summary>Public contract of the Identity module (ARC-02.1). Other modules may reference only this assembly.</summary>
public static class IdentityEvents
{
    public const string Module = "Identity";

    /// <summary>EVT-01: a new user signed in for the first time (03 §5).</summary>
    public const string UserRegistered = "UserRegistered";

    /// <summary>EVT-04: the user asked for their account to be deleted (ID-05.1); consumers purge or anonymise.</summary>
    public const string AccountDeletionRequested = "AccountDeletionRequested";

    /// <summary>
    /// EVT-04: the account was anonymised and its sessions deleted (ID-05.1, DB-01.4). Nothing more can be done in
    /// the user's name, so a consumer that acts again here catches what the user did between the request and this.
    /// </summary>
    public const string AccountClosed = "AccountClosed";
}

/// <summary>EVT-01 payload: ids and locale only, never the phone (ARC-09.1).</summary>
public sealed record UserRegisteredPayload(Guid UserId, string Locale);

/// <summary>EVT-04 AccountDeletionRequested payload (03 §5: userId, requestId).</summary>
public sealed record AccountDeletionRequestedPayload(Guid UserId, Guid RequestId);

/// <summary>EVT-04 AccountClosed payload (03 §5: userId, requestId).</summary>
public sealed record AccountClosedPayload(Guid UserId, Guid RequestId);
