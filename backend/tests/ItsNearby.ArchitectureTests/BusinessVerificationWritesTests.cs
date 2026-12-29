using System.Text.RegularExpressions;

namespace ItsNearby.ArchitectureTests;

/// <summary>
/// What an owner asked for waits for staff only while the business is VERIFIED: a new name (migration 0058) and a
/// website (0086, ST-121). A write that changes <c>verification_status</c> therefore ends both, or what the last
/// owner asked for waits again after the next verification. <c>DecisionWrites</c> puts the link back on a reclaim;
/// <c>OwnerlessBusinesses</c> empties both through <c>OwnerDataScrub</c>. A new writer (PROV-03.4's re-verification,
/// a staff revoke) fails this test until it is checked for the same, and added here. It scans C# only.
/// </summary>
public sealed class BusinessVerificationWritesTests
{
    // The SET part alone: a statement that only reads the status, after its WHERE, isn't a writer.
    private static readonly Regex VerificationStatusWrite = new(
        @"\bUPDATE\s+(?:ONLY\s+)?provider\.businesses\b(?:(?!\bWHERE\b).)*?\bverification_status\s*=",
        RegexOptions.IgnoreCase | RegexOptions.Singleline);

    [Fact]
    public void Only_the_claim_decision_and_the_last_owners_leaving_write_a_business_verification_status()
    {
        var writers = SourceTree.CSharpFilesUnder(SourceTree.SourceRoot())
            .Where(path => VerificationStatusWrite.IsMatch(File.ReadAllText(path)))
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal);

        Assert.Equal(["DecisionWrites.cs", "OwnerlessBusinesses.cs"], writers);
    }
}
