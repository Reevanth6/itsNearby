namespace ItsNearby.Modules.Identity.Contracts;

/// <summary>The policy types a user accepts (LEG-04).</summary>
public static class LegalPolicyTypes
{
    public const string Terms = "TERMS";
    public const string Privacy = "PRIVACY";
}

/// <summary>A published policy: its current version and the date it took effect, when configured (LEG-04).</summary>
public sealed record LegalPolicy(string Type, string Version, DateOnly? EffectiveDate);

/// <summary>
/// The current Terms and Privacy Notice (ST-080 design §10), from Identity's settings, so the legal pages, the apps and
/// the consent checks share one source.
/// </summary>
public interface ILegalPolicies
{
    IReadOnlyList<LegalPolicy> Current();
}
