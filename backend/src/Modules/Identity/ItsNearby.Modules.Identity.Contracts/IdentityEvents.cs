namespace ItsNearby.Modules.Identity.Contracts;

/// <summary>Public contract of the Identity module (ARC-02.1). Other modules may reference only this assembly.</summary>
public static class IdentityEvents
{
    public const string Module = "Identity";

    /// <summary>EVT-01: a new user signed in for the first time (03 §5).</summary>
    public const string UserRegistered = "UserRegistered";
}

/// <summary>EVT-01 payload: ids and locale only, never the phone (ARC-09.1).</summary>
public sealed record UserRegisteredPayload(Guid UserId, string Locale);
