using ItsNearby.Modules.Provider;

namespace ItsNearby.UnitTests;

/// <summary>
/// ST-052 AD-03, security S-2 and S-12: a phone OTP proves the draft's number, not a linked listing's.
/// </summary>
public sealed class PhoneOtpProofTests
{
    [Theory]
    [InlineData("BUSINESS_PHONE_OTP", false, true, true)]
    [InlineData("BUSINESS_PHONE_OTP", true, false, false)]
    [InlineData("STOREFRONT_PHOTO", false, false, true)]
    [InlineData("STOREFRONT_PHOTO", true, false, true)]
    public void A_phone_otp_counts_and_is_routed_only_while_the_claim_is_unlinked(string evidenceType, bool isLinked,
        bool counts, bool keeps)
    {
        Assert.Equal(counts, PhoneOtpProof.Counts(evidenceType, isLinked));
        Assert.Equal(keeps, PhoneOtpProof.Keeps(evidenceType, isLinked));
    }
}
