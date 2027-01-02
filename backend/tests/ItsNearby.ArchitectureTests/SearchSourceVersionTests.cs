using System.Text.RegularExpressions;

namespace ItsNearby.ArchitectureTests;

/// <summary>
/// ST-051 slice 4b (migration 0054, design §21): a branch's search document is rewritten only when its source version
/// grows, and that version is the branch's and the business's row versions added. A business's categories live in
/// their own table, so a write to them that left the business row alone would leave every branch's document with
/// the old categories. <c>BusinessDraftService</c> (create), <c>BusinessProfileService</c> (API-40.4, ST-053 slice b0)
/// and <c>StarterListingWriter</c> (ST-083: a new listing, or one that changed on the map) write the business row in
/// the same transaction; a new writer fails this test until it is checked for the same, and added here. It scans C#
/// only: SQL in a migration (a data fix, a trigger) is checked by that migration's review (developer notes, ST-051
/// slice 4b).
/// </summary>
public sealed class SearchSourceVersionTests
{
    private static readonly Regex BusinessCategoriesWrite = new(
        @"\b(?:INSERT\s+INTO|UPDATE(?:\s+ONLY)?|DELETE\s+FROM|MERGE\s+INTO|TRUNCATE(?:\s+TABLE)?)\s+"
        + @"provider\.business_categories\b",
        RegexOptions.IgnoreCase);

    [Fact]
    public void Only_writers_of_the_business_row_write_business_categories()
    {
        var writers = SourceTree.CSharpFilesUnder(SourceTree.SourceRoot())
            .Where(path => BusinessCategoriesWrite.IsMatch(File.ReadAllText(path)))
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal);

        Assert.Equal(["BusinessDraftService.cs", "BusinessProfileService.cs", "StarterListingWriter.cs"], writers);
    }
}
