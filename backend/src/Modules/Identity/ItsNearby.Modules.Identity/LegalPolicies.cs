using ItsNearby.Modules.Identity.Contracts;

namespace ItsNearby.Modules.Identity;

/// <summary><see cref="ILegalPolicies"/> from "Identity:Privacy" (LEG-04): the versions consent is asked for.</summary>
internal sealed class ConfiguredLegalPolicies(PrivacyOptions options) : ILegalPolicies
{
    private readonly IReadOnlyList<LegalPolicy> _current =
    [
        new(LegalPolicyTypes.Terms, options.TermsVersion, options.TermsEffectiveDate),
        new(LegalPolicyTypes.Privacy, options.PrivacyVersion, options.PrivacyEffectiveDate)
    ];

    public IReadOnlyList<LegalPolicy> Current() => _current;
}
