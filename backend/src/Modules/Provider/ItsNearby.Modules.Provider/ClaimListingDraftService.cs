using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>
/// PROV-02.1, INV-04 (ST-119 design §4): the claimant keeps, or throws away, what they would like the listing to say.
/// Nothing here touches the listing: it changes only by the owner's own Save (API-40.4) after the approval.
/// </summary>
public sealed class ClaimListingDraftService(IDbConnectionFactory database)
{
    private static readonly Error AlreadyKept = new(ErrorCodes.PreconditionRequired,
        "A draft is kept already. Read the claim again and send its version as If-Match.",
        StatusCodes.Status428PreconditionRequired);

    /// <summary>
    /// Keeps the draft whole, at the <paramref name="version"/> read (null: none was kept). The claim row is locked
    /// first, which a decision, a withdrawal and the expiry take too, so nothing is kept on a claim that just closed.
    /// </summary>
    public async Task<Result<ListingDraftDto>> KeepAsync(ClaimantsClaim mine, int? version,
        KeepListingDraftRequest request, CancellationToken ct)
    {
        var words = BusinessFieldRules.CheckWords(new ListingWords(request.DisplayName ?? "", request.Description,
            request.Website));
        if (!words.IsSuccess) return Result<ListingDraftDto>.Fail(words.Error);

        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var takesDraft = await connection.QuerySingleOrDefaultAsync<bool?>(new CommandDefinition($"""
            SELECT {ClaimListingDrafts.TakesDraftSql} FROM provider.claims claim
            WHERE claim.id = @ClaimId AND claim.claimant_user_id = @Claimant
            FOR NO KEY UPDATE
            """, new { mine.ClaimId, mine.Claimant, openStatuses = ClaimStatuses.Open.ToArray() }, transaction,
            cancellationToken: ct));
        if (takesDraft is null) return Result<ListingDraftDto>.Fail(ProviderErrors.NotFound);
        if (takesDraft is false) return Result<ListingDraftDto>.Fail(ProviderErrors.InvalidTransition);

        var kept = await StoreAsync(connection, transaction, mine.ClaimId, version, words.Value, ct);
        if (kept is null)
            return Result<ListingDraftDto>.Fail(version is null ? AlreadyKept : ProviderErrors.VersionConflict);
        await transaction.CommitAsync(ct);
        return Result<ListingDraftDto>.Ok(kept.ToDto());
    }

    /// <summary>
    /// Throws the draft away, in whatever status the claim is; true too when there was none. False when the claim isn't
    /// the caller's.
    /// </summary>
    public async Task<Result<bool>> DeleteAsync(ClaimantsClaim mine, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var isMine = await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            WITH mine AS (SELECT id FROM provider.claims WHERE id = @ClaimId AND claimant_user_id = @Claimant),
                 deleted AS (DELETE FROM provider.claim_listing_drafts draft USING mine WHERE draft.claim_id = mine.id)
            SELECT EXISTS (SELECT 1 FROM mine)
            """, mine, cancellationToken: ct));
        return isMine ? Result<bool>.Ok(true) : Result<bool>.Fail(ProviderErrors.NotFound);
    }

    /// <summary>One statement decides by the row as it is now: null when another device kept something meanwhile.
    /// </summary>
    private static Task<ClaimListingDrafts.OnClaimPage?> StoreAsync(NpgsqlConnection connection,
        NpgsqlTransaction transaction, Guid claimId, int? version, ListingWords words, CancellationToken ct)
    {
        const string returned = """
            RETURNING display_name AS displayName, description, website_url AS website, updated_at AS keptAt, version
            """;
        var sql = version is null
            ? $"""
                INSERT INTO provider.claim_listing_drafts (claim_id, display_name, description, website_url)
                VALUES (@claimId, @DisplayName, @Description, @Website)
                ON CONFLICT (claim_id) DO NOTHING
                {returned}
                """
            : $"""
                UPDATE provider.claim_listing_drafts
                SET display_name = @DisplayName, description = @Description, website_url = @Website
                WHERE claim_id = @claimId AND version = @version
                {returned}
                """;
        return connection.QuerySingleOrDefaultAsync<ClaimListingDrafts.OnClaimPage>(new CommandDefinition(sql,
            new { claimId, version, words.DisplayName, words.Description, words.Website }, transaction,
            cancellationToken: ct));
    }
}

/// <summary>A claim as its claimant names it: both ids go into every statement (security review ST-050 S-1).</summary>
public sealed record ClaimantsClaim(Guid Claimant, Guid ClaimId);
