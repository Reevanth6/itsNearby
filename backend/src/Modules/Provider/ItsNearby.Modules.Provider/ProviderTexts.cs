using ItsNearby.Infrastructure;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The shop's texts that go public without staff, and so are read for barred words (BUG-100 design §2). A business's
/// name isn't one: staff see it at the verification and at each rename (DEC-055).
/// </summary>
public static class ProviderTexts
{
    public const string JobType = "provider.check-words";

    private const string Holds = "provider.text_holds";

    /// <summary>The first day whose label can still be shown: yesterday's hours can run past midnight.</summary>
    private const string FirstShownDaySql = "((now() AT TIME ZONE 'Asia/Kolkata')::date - 1)";

    public static readonly ScreenedTable Businesses = new("provider.businesses", Holds, $"""
        SELECT id, id AS businessId, '{HeldTexts.Description}' AS field,
               array_remove(ARRAY[description], NULL) AS texts
        FROM provider.businesses WHERE id = ANY(@ids)
        """);

    /// <summary>Only the public address: a private or a waiting one is no customer's to read (LOC-05).</summary>
    public static readonly ScreenedTable Branches = new("provider.branches", Holds, $"""
        SELECT branch.id, branch.business_id AS businessId, held.field, array_remove(held.texts, NULL) AS texts
        FROM provider.branches branch
        CROSS JOIN LATERAL (VALUES ('{HeldTexts.Name}', ARRAY[branch.name, branch.name_kn]),
                                   ('{HeldTexts.Address}', ARRAY[branch.public_address_text])) AS held(field, texts)
        WHERE branch.id = ANY(@ids)
        """);

    /// <summary>
    /// Days that are over are no longer shown, except yesterday's, which can run past midnight; an owner can't delete
    /// them, so nothing about them waits for staff: the job ends the hold of such a label.
    /// </summary>
    public static readonly ScreenedTable SpecialHours = new("provider.branch_special_hours", Holds, $"""
        SELECT hours.id, branch.business_id AS businessId, '{HeldTexts.Label}' AS field,
               array_remove(ARRAY[CASE WHEN hours.date_to >= {FirstShownDaySql}
                                       THEN hours.note END], NULL) AS texts
        FROM provider.branch_special_hours hours
        JOIN provider.branches branch ON branch.id = hours.branch_id
        WHERE hours.id = ANY(@ids)
        """)
    {
        AlsoDueSql = $"(words_hidden <> ARRAY[]::text[] AND date_to < {FirstShownDaySql})"
    };

    public static readonly IReadOnlyList<ScreenedTable> All = [Businesses, Branches, SpecialHours];
}
