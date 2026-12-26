namespace ItsNearby.Modules.Trust;

/// <summary>What a report says is wrong (RPT-01; the codes are 03 §3.6's, with WRONG_HOURS, DEC-093 item 6).</summary>
internal static class ReportReasons
{
    public const string WrongPhone = "WRONG_PHONE";
    public const string WrongLocation = "WRONG_LOCATION";
    public const string WrongCoverage = "WRONG_COVERAGE";
    public const string WrongHours = "WRONG_HOURS";
    public const string PermanentlyClosed = "PERMANENTLY_CLOSED";
    public const string WrongPrice = "WRONG_PRICE";
    public const string WrongStock = "WRONG_STOCK";
    public const string Suspicious = "SUSPICIOUS_BEHAVIOR";
    public const string Other = "OTHER";

    private static readonly IReadOnlySet<string> OfShops = new HashSet<string>(StringComparer.Ordinal)
    {
        WrongPhone, WrongLocation, WrongCoverage, WrongHours, PermanentlyClosed, Suspicious, Other
    };

    private static readonly IReadOnlySet<string> OfOffers =
        new HashSet<string>(StringComparer.Ordinal) { WrongPrice, WrongStock, Suspicious, Other };

    /// <summary>The reasons of <see cref="IsStaffOnly"/>, for a query.</summary>
    public static readonly string[] StaffOnly = [Suspicious, Other];

    /// <summary>Whether this can be said of a shop, or of one of its items.</summary>
    public static bool Fits(string? reason, bool isOffer) =>
        reason is not null && (isOffer ? OfOffers : OfShops).Contains(reason);

    /// <summary>
    /// DEC-093 item 2: a possible fraud goes to staff alone. So does "something else": what it is about is only in the
    /// person's own words, which the shop never sees (RPT-01.2). Both need a text.
    /// </summary>
    public static bool IsStaffOnly(string reason) => StaffOnly.Contains(reason);
}

/// <summary>What a shop answers (DEC-093 item 2), and how a case ends.</summary>
internal static class ReportAnswers
{
    public const string Fixed = "FIXED";
    public const string Right = "RIGHT";
}

internal static class ReportOutcomes
{
    /// <summary>Closed by the shop's own answer: a report within 30 days opens it again.</summary>
    public const string ShopFixed = "SHOP_FIXED";
    public const string ShopSaysRight = "SHOP_SAYS_RIGHT";

    public static readonly IReadOnlySet<string> OfStaff = new HashSet<string>(StringComparer.Ordinal)
    {
        "NOTHING_WRONG", "FIXED", "STAFF_ACTED", "NOT_GENUINE"
    };

    public static bool IsShops(string? outcome) => outcome is ShopFixed or ShopSaysRight;
}

/// <summary>What happened to a case, as its history names it.</summary>
internal static class ReportEvents
{
    public const string ShopAsked = "SHOP_ASKED";
    public const string StaffAskedShop = "STAFF_ASKED_SHOP";
    public const string ShopAnswered = "SHOP_ANSWERED";
    public const string Reopened = "REOPENED";
    public const string StaffClosed = "STAFF_CLOSED";
}
