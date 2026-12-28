namespace ItsNearby.Modules.Trust;

/// <summary>
/// The rules of reports ("Trust:Reports"; ST-071 design §2 to §4). Every value is a provisional build default, so it
/// lives in config and is checked at start.
/// </summary>
public sealed class ReportOptions
{
    public const string Section = "Trust:Reports";

    /// <summary>DEC-093 item 4: how long a shop has to answer before staff look.</summary>
    public int ShopAnswersWithinDays { get; set; } = 3;

    /// <summary>RPT-02.1: this many different people outweigh the shop's word.</summary>
    public int PeopleOutweighingShop { get; set; } = 3;

    /// <summary>DEC-104 item 2: this many people saying "fraud" put a listing a little lower in a search.</summary>
    public int PeopleForSeriousReport { get; set; } = 3;

    /// <summary>A report this soon after the shop closed a case is about the same thing, and opens it again.</summary>
    public int ReopensWithinDays { get; set; } = 30;

    /// <summary>RPT-02.4: the staff's own time, for a possible fraud and for the rest.</summary>
    public int FraudWithinHours { get; set; } = 24;
    public int OthersWithinHours { get; set; } = 72;

    /// <summary>RPT-01.1: reports a day for a device, and for an internet address.</summary>
    public int PerDevicePerDay { get; set; } = 3;
    public int PerNetworkPerDay { get; set; } = 10;

    /// <summary>Design §4: everyone together an hour; frauds have their own, so one flood can't silence the
    /// other.</summary>
    public int EveryonePerHour { get; set; } = 300;
    public int EveryoneFraudsPerHour { get; set; } = 100;

    /// <summary>Design §4: new cases a day about one branch, counted apart for those only staff see.</summary>
    public int NewCasesPerBranchPerDay { get; set; } = 10;

    /// <summary>Design §4: a case stores no more than this; a later report changes nothing.</summary>
    public int StoredPerCase { get; set; } = 100;

    /// <summary>Design §3: how long the keys, the texts and the case are kept.</summary>
    public int KeysKeptDays { get; set; } = 90;
    public int TextKeptDaysAfterClosing { get; set; } = 90;
    public int TextKeptDaysAtMost { get; set; } = 180;
    public int ClosedCasesKeptDays { get; set; } = 730;

    public void EnsureValid()
    {
        var values = new Dictionary<string, int>
        {
            [nameof(ShopAnswersWithinDays)] = ShopAnswersWithinDays,
            [nameof(PeopleOutweighingShop)] = PeopleOutweighingShop,
            [nameof(PeopleForSeriousReport)] = PeopleForSeriousReport,
            [nameof(ReopensWithinDays)] = ReopensWithinDays,
            [nameof(FraudWithinHours)] = FraudWithinHours,
            [nameof(OthersWithinHours)] = OthersWithinHours,
            [nameof(PerDevicePerDay)] = PerDevicePerDay,
            [nameof(PerNetworkPerDay)] = PerNetworkPerDay,
            [nameof(EveryonePerHour)] = EveryonePerHour,
            [nameof(EveryoneFraudsPerHour)] = EveryoneFraudsPerHour,
            [nameof(NewCasesPerBranchPerDay)] = NewCasesPerBranchPerDay,
            [nameof(StoredPerCase)] = StoredPerCase,
            [nameof(KeysKeptDays)] = KeysKeptDays,
            [nameof(TextKeptDaysAfterClosing)] = TextKeptDaysAfterClosing,
            [nameof(TextKeptDaysAtMost)] = TextKeptDaysAtMost,
            [nameof(ClosedCasesKeptDays)] = ClosedCasesKeptDays
        };
        foreach (var (name, value) in values.Where(entry => entry.Value <= 0))
            throw new InvalidOperationException($"{Section}:{name} must be greater than 0 (was {value}).");
        // A case reopens by its reporters' keys: without them the person a false answer silenced would be a stranger.
        if (KeysKeptDays < ReopensWithinDays + ShopAnswersWithinDays)
            throw new InvalidOperationException(
                $"{Section}:{nameof(KeysKeptDays)} must cover the shop's days and the days a case can open again.");
    }
}
