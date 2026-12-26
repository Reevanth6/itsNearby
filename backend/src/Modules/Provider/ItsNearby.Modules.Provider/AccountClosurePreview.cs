using System.Data.Common;
using Dapper;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider.Contracts;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// What <see cref="OwnerlessBusinesses"/> and <see cref="ClaimantDeletion"/> would do to a person's businesses (ST-115
/// design §3.2): those they own, and the drafts only they can see. <c>AccountClosurePreviewTests</c> compares each
/// outcome with what the deletion then does.
/// </summary>
internal sealed class AccountClosurePreview(IProviderRoles roles) : IAccountClosurePreview
{
    /// <summary>More roles than anyone holds; a cap, so the read stays bounded (CS-42).</summary>
    private const int MaxRoles = 500;

    public async Task<IReadOnlyList<ClosingBusiness>> BusinessesOfAsync(DbConnection connection,
        DbTransaction? transaction, Guid userId, CancellationToken ct)
    {
        var owned = (await roles.BusinessesWithRolesAsync(connection, transaction, userId, MaxRoles, ct))
            .Where(holding => holding.Role == ProviderRoleNames.Owner).Select(holding => holding.BusinessId)
            .Distinct().ToList();
        var shared = await roles.OwnedByOthersAsync(connection, transaction, userId, owned, ct);
        var businesses = await connection.QueryAsync<BusinessRow>(new CommandDefinition("""
            SELECT id, display_name AS name, publication_status AS publicationStatus,
                   operational_status AS operationalStatus,
                   EXISTS (SELECT 1 FROM provider.branches branch
                           WHERE branch.business_id = business.id AND branch.archived_at IS NULL
                             AND branch.location_type <> 'SERVICE_AREA_ONLY') AS hasPublicPlace
            FROM provider.businesses business
            WHERE archived_at IS NULL
              AND (id = ANY(@owned) OR (created_by = @userId AND publication_status = 'DRAFT'
                                        AND verification_status <> ALL(@ending)))
            ORDER BY display_name, id
            """, new { owned, userId, ending = ProviderScope.CreatorEndingVerifications }, transaction,
            cancellationToken: ct));
        return businesses.Select(business => new ClosingBusiness(business.Id, business.Name,
            shared.Contains(business.Id)
                ? ClosureOutcomes.StaysWithCoOwner
                : OutcomeWithoutOwner(business.PublicationStatus, business.OperationalStatus),
            business.HasPublicPlace)).ToList();
    }

    /// <summary>What becomes of a business that loses its last owner: the deletion's own rule (BUG-032 §2).</summary>
    public static string OutcomeWithoutOwner(string publicationStatus, string operationalStatus) =>
        publicationStatus == BusinessPublicationStatuses.Draft ? ClosureOutcomes.Removed
        : operationalStatus == OperationalStatuses.Suspended ? ClosureOutcomes.StaysSuspended
        : ClosureOutcomes.StaysUnmanaged;

    private sealed record BusinessRow(Guid Id, string Name, string PublicationStatus, string OperationalStatus,
        bool HasPublicPlace);
}
