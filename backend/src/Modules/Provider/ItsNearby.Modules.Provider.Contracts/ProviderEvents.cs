namespace ItsNearby.Modules.Provider.Contracts;

/// <summary>Public contract of the Provider module (ARC-02.1). Other modules may reference only this assembly.</summary>
public static class ProviderEvents
{
    public const string Module = "Provider";

    /// <summary>A business was created, as a draft (03 §2 Provider events).</summary>
    public const string BusinessCreated = "BusinessCreated";

    /// <summary>
    /// A claim was submitted for review (EVT-06): the admin queue and the claimant's receipt consume it.
    /// </summary>
    public const string ClaimSubmitted = "ClaimSubmitted";
}

/// <summary>BusinessCreated: ids only (ARC-09.1).</summary>
public sealed record BusinessCreatedPayload(Guid BusinessId, Guid CreatedByUserId);

/// <summary>ClaimSubmitted (EVT-06): ids, the claim type and the conflict group, if any (ARC-09.1).</summary>
public sealed record ClaimSubmittedPayload(Guid ClaimId, Guid BusinessId, string ClaimType, Guid? ConflictGroupId);
