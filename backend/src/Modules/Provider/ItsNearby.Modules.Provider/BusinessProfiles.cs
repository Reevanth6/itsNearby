using System.Text.Json.Serialization;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// API-40.4 GET and PATCH (ST-053 design §17.2, §21.2): a business as the people who run it see it. Only holders of
/// <c>business.profile.edit</c> get <see cref="LegalName"/> and <see cref="PendingName"/> (security review ST-053
/// S-12, S-19); for anyone else the keys are left out, as they are when there is no value, so the answer doesn't say
/// which. <see cref="Permissions"/> lists the business-level permissions the caller holds (S-14); the API still
/// decides every write. <see cref="Website"/> is the link asked for, with <see cref="WebsiteReview"/> while it waits
/// for staff; for anyone who may not edit it is the one customers get (ST-121). <see cref="ClaimDraft"/> is what the
/// caller themselves prepared while their claim was checked (PROV-02.1, ST-119 design §4.3): no other owner or editor
/// gets it.
/// </summary>
public sealed record ProviderBusinessDto(
    Guid Id,
    string DisplayName,
    string? DisplayNameKn,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LegalName,
    Guid PrimaryCategoryId,
    IReadOnlyList<Guid> CategoryIds,
    string? Description,
    string? Website,
    string VerificationStatus,
    string PublicationStatus,
    string ManagementStatus,
    string OperationalStatus,
    string? OperationalReasonCode,
    DateOnly? ReopensOn,
    int BranchCount,
    int PublishedBranchCount,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PendingNameDto? PendingName,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WebsiteReviewDto? WebsiteReview,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ClaimDraftDto? ClaimDraft,
    int Version);

/// <summary>
/// DEC-055: a verified business's new names, waiting for staff review since <see cref="RequestedAt"/>.
/// </summary>
public sealed record PendingNameDto(string DisplayName, string? DisplayNameKn, DateTimeOffset RequestedAt);

/// <summary>An API-40.4 PATCH: who, which business, the version they read (If-Match), and the change.</summary>
public sealed record BusinessProfileUpdate(Guid Caller, Guid BusinessId, int Version, UpdateBusinessRequest Request);

/// <summary>A business's two names, as a pair: the English one and the optional Kannada one.</summary>
public sealed record BusinessNames(string DisplayName, string? DisplayNameKn);

/// <summary>What a rename does to the waiting names (DEC-055).</summary>
public enum RenameStep
{
    None,
    Request,
    Withdraw
}

/// <summary>
/// What a PATCH stores: the public fields, the waiting names after it (null for none), the rename step, the audit's
/// field codes of the other changes, and whether customers will see a change.
/// </summary>
public sealed record BusinessProfilePlan(BusinessFields Stored, BusinessNames? Pending, RenameStep Rename,
    IReadOnlyList<string> RenamedFields, IReadOnlyList<string> ChangedFields)
{
    /// <summary>
    /// A change customers see: every changed field but the legal name, which is never public, and the website, which
    /// is public once staff approve it. Emptying an approved one is <see cref="BusinessProfileService"/>'s to notice.
    /// </summary>
    public bool IsPublicChange =>
        ChangedFields.Any(changed => changed is not (BusinessFieldCodes.LegalName or BusinessFieldCodes.Website));
}

/// <summary>
/// The field codes the audit rows name (design §22.4): codes, never values, as the audit diff allows (OPS-01.1).
/// </summary>
public static class BusinessFieldCodes
{
    public const string DisplayName = "DISPLAY_NAME";
    public const string DisplayNameKn = "DISPLAY_NAME_KN";
    public const string LegalName = "LEGAL_NAME";
    public const string Description = "DESCRIPTION";
    public const string Website = "WEBSITE";
    public const string Categories = "CATEGORIES";
}

/// <summary>
/// Plans an API-40.4 PATCH from the business as it is and the checked fields asked for (ST-053 design §21.2, DEC-055).
/// An open draft is private: everything is stored as asked. Any other business keeps its public names; a new pair
/// waits for staff review, replacing one already waiting, and asking for the public names again withdraws it.
/// </summary>
public static class BusinessProfilePlanner
{
    public static BusinessProfilePlan Plan(BusinessFields current, BusinessNames? waiting, BusinessFields target,
        bool namesNeedReview)
    {
        var changed = ChangedFieldsOf(current, target);
        if (!namesNeedReview) return new BusinessProfilePlan(target, null, RenameStep.None, [], changed);

        var publicNames = new BusinessNames(current.DisplayName, current.DisplayNameKn);
        var asked = new BusinessNames(target.DisplayName, target.DisplayNameKn);
        var stored = target with { DisplayName = current.DisplayName, DisplayNameKn = current.DisplayNameKn };
        if (asked == publicNames)
            return waiting is null
                ? new BusinessProfilePlan(stored, null, RenameStep.None, [], changed)
                : new BusinessProfilePlan(stored, null, RenameStep.Withdraw, NamesChanged(publicNames, waiting),
                    changed);
        return asked == waiting
            ? new BusinessProfilePlan(stored, waiting, RenameStep.None, [], changed)
            : new BusinessProfilePlan(stored, asked, RenameStep.Request, NamesChanged(publicNames, asked), changed);
    }

    /// <summary>The fields other than the names that the PATCH changes; the categories as a set.</summary>
    private static List<string> ChangedFieldsOf(BusinessFields current, BusinessFields target)
    {
        var changed = new List<string>();
        if (current.LegalName != target.LegalName) changed.Add(BusinessFieldCodes.LegalName);
        if (current.Description != target.Description) changed.Add(BusinessFieldCodes.Description);
        if (current.Website != target.Website) changed.Add(BusinessFieldCodes.Website);
        if (current.PrimaryCategoryId != target.PrimaryCategoryId
            || !current.CategoryIds.ToHashSet().SetEquals(target.CategoryIds))
            changed.Add(BusinessFieldCodes.Categories);
        return changed;
    }

    private static List<string> NamesChanged(BusinessNames publicNames, BusinessNames other)
    {
        var changed = new List<string>();
        if (publicNames.DisplayName != other.DisplayName) changed.Add(BusinessFieldCodes.DisplayName);
        if (publicNames.DisplayNameKn != other.DisplayNameKn) changed.Add(BusinessFieldCodes.DisplayNameKn);
        return changed;
    }
}
