namespace ItsNearby.Modules.Provider;

/// <summary>
/// S-2, S-12: a phone OTP proves the number it was sent to. That was the draft's, so once a claim is linked it proves
/// nothing about the listing. ST-051 changes this one rule, to count a number that is one of the listing's phones.
/// </summary>
internal static class PhoneOtpProof
{
    public const string EvidenceType = "BUSINESS_PHONE_OTP";

    /// <summary>Whether this item proves the claim's business phone.</summary>
    public static bool Counts(string evidenceType, bool isLinked) => evidenceType == EvidenceType && !isLinked;

    /// <summary>Whether routing still sees this item: anything but a phone OTP, or a phone OTP that counts.</summary>
    public static bool Keeps(string evidenceType, bool isLinked) =>
        evidenceType != EvidenceType || Counts(evidenceType, isLinked);
}
