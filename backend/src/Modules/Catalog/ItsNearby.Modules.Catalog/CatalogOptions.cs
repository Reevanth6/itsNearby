using Microsoft.Extensions.Configuration;

namespace ItsNearby.Modules.Catalog;

/// <summary>
/// The provisional limits of offers (ST-060 design §16, §23.6), each read and checked when the host starts (lesson "a
/// value marked PROVISIONAL lives in configuration"; B-9). The worker's retention and job settings are
/// <see cref="CatalogJobOptions"/>.
/// </summary>
public sealed class CatalogOptions
{
    public const string Section = "Catalog";

    /// <summary>
    /// <c>ck_batches_array</c> (migration 0056) holds at most this many; a larger setting would be a 500.
    /// </summary>
    public const int BatchesTableLimit = 10;

    /// <summary>ENT-01 (PROVISIONAL): offers not REMOVED in one branch.</summary>
    public int MaxOffersPerBranch { get; set; } = 1000;

    /// <summary>S-5: the business's own items, so a create-and-remove loop can't grow them without end.</summary>
    public int MaxItemsPerBusiness { get; set; } = 5000;

    /// <summary>08 G-3 sets no number; at most <see cref="BatchesTableLimit"/>.</summary>
    public int MaxBatchesPerOffer { get; set; } = BatchesTableLimit;

    /// <summary>S-11: how far ahead <c>validUntil</c> may be.</summary>
    public int MaxValidityDays { get; set; } = 365;

    public static CatalogOptions From(IConfiguration configuration)
    {
        var options = new CatalogOptions();
        configuration.GetSection(Section).Bind(options);
        options.EnsureValid();
        return options;
    }

    private void EnsureValid()
    {
        Require(MaxOffersPerBranch > 0, nameof(MaxOffersPerBranch), "greater than 0");
        Require(MaxItemsPerBusiness > 0, nameof(MaxItemsPerBusiness), "greater than 0");
        Require(MaxBatchesPerOffer is >= 1 and <= BatchesTableLimit, nameof(MaxBatchesPerOffer),
            $"between 1 and {BatchesTableLimit} (ck_batches_array)");
        Require(MaxValidityDays > 0, nameof(MaxValidityDays), "greater than 0");
    }

    private static void Require(bool isValid, string name, string rule)
    {
        if (!isValid) throw new InvalidOperationException($"{Section}:{name} must be {rule}.");
    }
}
