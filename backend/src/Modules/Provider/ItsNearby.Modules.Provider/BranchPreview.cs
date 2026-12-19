using System.Data;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Catalog.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>What <see cref="BranchPreviewService"/> builds with besides the database (CS-13).</summary>
public sealed record BranchPreviewSources(BranchAccess Access, ISearchVocabularySource Vocabulary, IClock Clock,
    IOfferCardSource OfferCards);

/// <summary>
/// <c>GET /v1/provider/branches/{id}/public-preview</c> (ST-053 design §14, architect F9, security review ST-053 S-4,
/// UX B1; LOC-05.2): the branch as customers would see it, draft or published, built by API-21.1's own
/// <see cref="ProfileBuilder"/> from the public projection's columns, so a leak in the profile shows in the preview
/// too. The signed-in variant: public contacts only. For those who may read the branch (API-40.7's
/// <c>branch.profile.edit</c>); anyone else, and an archived branch or business, gets the branch's 404 (API-04.2).
/// The check and the read share one repeatable-read snapshot, so a branch archived between them can't answer half.
/// </summary>
public sealed class BranchPreviewService(IDbConnectionFactory database, BranchPreviewSources sources)
{
    public async Task<Result<PublicBranchDto>> PreviewAsync(Guid caller, Guid branchId, string locale,
        CancellationToken ct)
    {
        var now = sources.Clock.UtcNow;
        BranchProfileRows rows;
        await using (var connection = await database.OpenAsync(ct))
        {
            await using var snapshot = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            if (await sources.Access.ReadAllowedAsync(connection, caller, branchId,
                    ProviderPermissions.BranchProfileEdit, ct) is null)
                return Result<PublicBranchDto>.Fail(ProviderErrors.BranchNotFound);
            rows = await ProfileStore.ReadPreviewAsync(connection, branchId, OpeningHours.LocalDate(now), ct);
            await snapshot.CommitAsync(ct);
        }
        var vocabulary = await sources.Vocabulary.GetAsync(ct);
        // The offers customers would see (ST-060 §12): none until the branch is public, as on its profile.
        var offers = await sources.OfferCards.PreviewAsync(branchId, locale, ct);
        return Result<PublicBranchDto>.Ok(ProfileBuilder.Branch(rows, vocabulary, locale, now, offers));
    }
}
