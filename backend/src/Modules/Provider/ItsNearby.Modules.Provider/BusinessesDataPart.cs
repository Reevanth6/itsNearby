using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// The businesses of a person's file (ID-05.3, DEC-092; ST-115 design §4): what a business of theirs
/// (<see cref="IPersonalBusinesses"/>) holds of a person, which is what <see cref="OwnerDataScrub"/> clears when its
/// last owner leaves, and its public texts. Of any other business they once added, only the name. Never the other
/// people who run it, or that staff suspended it for a reason they keep to themselves (ST-081).
/// </summary>
internal sealed class BusinessesDataPart(IPersonalBusinesses businesses, PrivateAddresses privateAddresses)
    : IPersonalDataPart
{
    private const string BusinessSql = """
        SELECT id, display_name AS name, display_name_kn AS nameKn, legal_name AS legalName, description,
               website_url AS website, approved_website_url AS websiteCustomersSee,
               previous_website_url AS previousWebsite, previous_display_name AS previousName,
               previous_display_name_kn AS previousNameKn, pending_display_name AS waitingName,
               pending_display_name_kn AS waitingNameKn, verification_status AS verificationStatus,
               publication_status AS publicationStatus, operational_status AS operationalStatus,
               management_status AS managementStatus, created_at AS createdAt, archived_at AS archivedAt
        FROM provider.businesses WHERE id = ANY(@own) ORDER BY created_at DESC, id DESC
        """;

    private const string BranchSql = """
        SELECT branch.id, branch.business_id AS businessId, branch.name, branch.name_kn AS nameKn,
               branch.location_type AS locationType, branch.status, branch.public_address_text AS publicAddress,
               locality.name_en AS area, branch.pincode, branch.city,
               ST_Y(branch.public_point::geometry) AS latitude, ST_X(branch.public_point::geometry) AS longitude,
               branch.pending_public_address_text AS waitingAddress, branch.pending_pincode AS waitingPincode,
               ST_Y(branch.pending_public_point::geometry) AS waitingLatitude,
               ST_X(branch.pending_public_point::geometry) AS waitingLongitude,
               live.status AS liveStatus, live.note AS liveNote, branch.created_at AS createdAt
        FROM provider.branches branch
        LEFT JOIN taxonomy.v_public_localities locality ON locality.locality_id = branch.locality_id
        LEFT JOIN provider.branch_live_status live ON live.branch_id = branch.id
        WHERE branch.business_id = ANY(@own) ORDER BY branch.created_at DESC, branch.id DESC
        """;

    public string Section => "businesses";

    public async Task<object> ReadAsync(PersonalDataReader reader, CancellationToken ct)
    {
        var own = await businesses.OwnAsync(reader.Connection, reader.Transaction, reader.UserId, ct);
        if (own.IsCut) reader.MarkShortened("businesses");
        var ids = new { own = own.Ids.ToArray(), reader.UserId };
        var profiles = await reader.ListAsync<BusinessRow>("businesses", BusinessSql, ids, ct);
        var branches = (await BranchesAsync(reader, ids, ct)).ToLookup(branch => branch.Branch.BusinessId);
        var once = await reader.ListAsync<OnceAdded>("businesses.onceAdded", """
            SELECT display_name AS name, created_at AS addedAt FROM provider.businesses
            WHERE created_by = @UserId AND id <> ALL(@own) ORDER BY created_at DESC, id DESC
            """, ids, ct);
        return new BusinessesSection(
            profiles.Select(profile => new BusinessInFile(profile, branches[profile.Id].ToList())).ToList(), once);
    }

    private async Task<List<BranchInFile>> BranchesAsync(PersonalDataReader reader, object ids, CancellationToken ct)
    {
        var branches = await reader.ListAsync<BranchRow>("businesses.branches", BranchSql, ids, ct);
        var contacts = (await reader.ListAsync<ContactRow>("businesses.contacts", """
            SELECT contact.branch_id AS branchId, contact.kind, contact.value, contact.is_public AS isPublic
            FROM provider.branch_contacts contact JOIN provider.branches branch ON branch.id = contact.branch_id
            WHERE branch.business_id = ANY(@own) ORDER BY contact.created_at DESC, contact.id DESC
            """, ids, ct)).ToLookup(contact => contact.BranchId);
        var earlierPhones = (await reader.ListAsync<EarlierPhonesRow>("businesses.earlierPhones", """
            SELECT change.branch_id AS branchId, change.previous_phones AS phones, change.occurred_at AS replacedAt
            FROM provider.branch_contact_changes change JOIN provider.branches branch ON branch.id = change.branch_id
            WHERE branch.business_id = ANY(@own) ORDER BY change.occurred_at DESC, change.id DESC
            """, ids, ct)).ToLookup(change => change.BranchId);
        var specialDays = (await reader.ListAsync<SpecialDaysRow>("businesses.specialDays", """
            SELECT day.branch_id AS branchId, day.date_from AS dateFrom, day.date_to AS dateTo, day.kind, day.note
            FROM provider.branch_special_hours day JOIN provider.branches branch ON branch.id = day.branch_id
            WHERE branch.business_id = ANY(@own) ORDER BY day.date_from DESC, day.id DESC
            """, ids, ct)).ToLookup(day => day.BranchId);
        var addresses = await privateAddresses.ReadAsync(reader.Connection, reader.Transaction,
            branches.Select(branch => branch.Id).ToList(), ct);
        return branches.Select(branch => new BranchInFile(branch, addresses.GetValueOrDefault(branch.Id),
            contacts[branch.Id].ToList(), earlierPhones[branch.Id].ToList(), specialDays[branch.Id].ToList())).ToList();
    }

    private sealed record BusinessesSection(IReadOnlyList<BusinessInFile> Yours, IReadOnlyList<OnceAdded> OnceAdded);

    private sealed record OnceAdded(string Name, DateTime AddedAt);

    private sealed record BusinessInFile(BusinessRow Business, IReadOnlyList<BranchInFile> Branches);

    private sealed record BusinessRow(Guid Id, string Name, string? NameKn, string? LegalName, string? Description,
        string? Website, string? WebsiteCustomersSee, string? PreviousWebsite, string? PreviousName,
        string? PreviousNameKn, string? WaitingName, string? WaitingNameKn, string VerificationStatus,
        string PublicationStatus, string OperationalStatus, string ManagementStatus, DateTime CreatedAt,
        DateTime? ArchivedAt);

    private sealed record BranchInFile(BranchRow Branch, PrivateAddressDto? PrivateAddress,
        IReadOnlyList<ContactRow> Contacts, IReadOnlyList<EarlierPhonesRow> EarlierPhones,
        IReadOnlyList<SpecialDaysRow> SpecialDays);

    private sealed record BranchRow(Guid Id, Guid BusinessId, string Name, string? NameKn, string LocationType,
        string Status, string? PublicAddress, string? Area, string? Pincode, string City, double? Latitude,
        double? Longitude, string? WaitingAddress, string? WaitingPincode, double? WaitingLatitude,
        double? WaitingLongitude, string? LiveStatus, string? LiveNote, DateTime CreatedAt);

    private sealed record ContactRow(Guid BranchId, string Kind, string Value, bool IsPublic);

    private sealed record SpecialDaysRow(Guid BranchId, DateOnly DateFrom, DateOnly DateTo, string Kind, string? Note);

    // Properties, not a constructor: Dapper reports an array column as System.Array, which matches no constructor.
    private sealed record EarlierPhonesRow
    {
        public Guid BranchId { get; init; }
        public string[] Phones { get; init; } = [];
        public DateTime ReplacedAt { get; init; }
    }
}
