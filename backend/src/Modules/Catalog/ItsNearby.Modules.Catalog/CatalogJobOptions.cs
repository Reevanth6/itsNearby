using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// The worker's offer jobs (ST-060 design §8, §16, §23.4.1, §23.6): expiry and purge, each value provisional and
/// checked when the worker starts (lesson "a startup check reads the value, not only that the setting exists").
/// The retentions must stay at least a day above the floors the history and offer triggers of migration 0056 hold as
/// constants (30 days for a removed offer, 90 for a confirmation): the purge's cut-offs come from the worker's clock
/// and the triggers' from the database's, so at the floor a little clock skew would make a trigger refuse a row the
/// job chose, roll its batch back and stall every later step (security code review C-10).
/// </summary>
public sealed class CatalogJobOptions
{
    /// <summary>catalog.guard_offer_delete and guard_history_mutation: a removed offer older than this.</summary>
    public const int RemovedFloorDays = 30;

    /// <summary>catalog.guard_history_mutation: a confirmation, or a price row's actor, older than this.</summary>
    public const int HistoryFloorDays = 90;

    /// <summary>How far above a trigger's floor a retention must stay (C-10).</summary>
    public const int MarginDays = 1;

    private const string Section = CatalogOptions.Section;

    /// <summary>Owner Q10: how long a REMOVED offer, or an archived branch's, is kept before it is deleted.</summary>
    public int RemovedRetentionDays { get; private init; }

    /// <summary>Q20, S-7: confirmations older than this are deleted, and the price history's actor nulled.</summary>
    public int HistoryRetentionDays { get; private init; }

    /// <summary>ARC-04.8: how often the expiry job runs.</summary>
    public int ExpiryIntervalMinutes { get; private init; }

    /// <summary>Offers expired in one transaction; a full batch queues the next.</summary>
    public int ExpiryBatchSize { get; private init; }

    /// <summary>Rows each purge step takes in one transaction; a full batch queues the next.</summary>
    public int PurgeBatchSize { get; private init; }

    public static CatalogJobOptions From(IConfiguration configuration) => new()
    {
        RemovedRetentionDays = Read(configuration, "RemovedRetentionDays", 180, RemovedFloorDays + MarginDays),
        HistoryRetentionDays = Read(configuration, "HistoryRetentionDays", 365, HistoryFloorDays + MarginDays),
        ExpiryIntervalMinutes = Read(configuration, "Expiry:IntervalMinutes", 5, 1),
        ExpiryBatchSize = Read(configuration, "Expiry:BatchSize", 500, 1),
        PurgeBatchSize = Read(configuration, "Purge:BatchSize", 500, 1)
    };

    /// <summary>
    /// The setting as a whole number of at least <paramref name="minimum"/>; anything else stops the start.
    /// </summary>
    private static int Read(IConfiguration configuration, string key, int fallback, int minimum)
    {
        var text = configuration[$"{Section}:{key}"];
        if (text is null) return fallback;
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value < minimum)
            throw new InvalidOperationException($"{Section}:{key} must be a whole number of at least {minimum}.");
        return value;
    }
}
