using System.Text;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;

namespace ItsNearby.Modules.Provider;

/// <summary>The answer to a create: the draft, or the duplicates the caller must acknowledge, or an error.</summary>
public sealed record CreateBusinessOutcome(BusinessDto? Created, IReadOnlyList<DuplicateCandidate>? Duplicates,
    Error? Error);

/// <summary>
/// Draft businesses (API-40.1–40.4, PROV-01.1, INV-04). Anyone signed in may create one; it stays a DRAFT, readable
/// and editable by its creator only, until a moderator verifies it (ST-052). Nothing here can change a published
/// listing: every read and write is limited to the caller's own unverified draft, and anything else is 404.
/// </summary>
public sealed class BusinessDraftService(IDbConnectionFactory database, ISearchVocabularySource vocabularySource,
    IIdGenerator ids, OutboxWriter outbox)
{
    private const string BusinessAggregate = "Business";

    // The caller's own draft: the one access a draft creator has (API-40.4). A verification, even one later revoked,
    // ends it for good (security review ST-060 S-13, the same condition as ProviderScope's creator rule).
    private const string OwnDraft = """
        business.id = @businessId AND business.created_by = @caller AND business.publication_status = 'DRAFT'
        AND business.verification_status NOT IN ('VERIFIED', 'REVOKED') AND business.archived_at IS NULL
        """;

    private const string SelectDraft = $"""
        SELECT business.id, business.display_name AS displayName, business.display_name_kn AS displayNameKn,
               business.legal_name AS legalName, business.primary_category_id AS primaryCategoryId,
               ARRAY(SELECT category.category_id FROM provider.business_categories category
                     WHERE category.business_id = business.id ORDER BY category.is_primary DESC, category.category_id)
                 AS categoryIds,
               business.description, business.website_url AS website,
               business.verification_status AS verificationStatus, business.publication_status AS publicationStatus,
               business.management_status AS managementStatus, business.version
        FROM provider.businesses business
        WHERE {OwnDraft}
        """;

    /// <summary>API-40.2: possible duplicates of what the caller is about to create.</summary>
    public async Task<Result<IReadOnlyList<DuplicateCandidate>>> CheckDuplicatesAsync(Guid caller,
        DuplicateCheckRequest request, CancellationToken ct)
    {
        var query = DuplicateQueryOf(caller, request);
        if (!query.IsSuccess) return Result<IReadOnlyList<DuplicateCandidate>>.Fail(query.Error);

        var vocabulary = await vocabularySource.GetAsync(ct);
        await using var connection = await database.OpenAsync(ct);
        return Result<IReadOnlyList<DuplicateCandidate>>.Ok(
            await DuplicateFinder.FindAsync(connection, query.Value, vocabulary, ct));
    }

    /// <summary>
    /// API-40.3: a new DRAFT business, unless it looks like an existing one and the caller hasn't acknowledged that.
    /// The acknowledgement is stored for the moderator (security review ST-050 S-6).
    /// </summary>
    public async Task<CreateBusinessOutcome> CreateAsync(Guid caller, CreateBusinessRequest request,
        Guid correlationId, CancellationToken ct)
    {
        if (request.DisplayName is null || request.PrimaryCategoryId is not { } primaryCategoryId)
            return new(null, null, ProviderErrors.Validation("displayName and primaryCategoryId are required."));
        var vocabulary = await vocabularySource.GetAsync(ct);
        var fields = BusinessFieldRules.Check(new BusinessFields(request.DisplayName, request.DisplayNameKn,
            request.LegalName, primaryCategoryId, request.CategoryIds ?? [], request.Description, request.Website),
            vocabulary);
        if (!fields.IsSuccess) return new(null, null, fields.Error);

        await using var connection = await database.OpenAsync(ct);
        var duplicates = await DuplicateFinder.FindAsync(connection,
            new DuplicateQuery(caller, fields.Value.DisplayName, null, null, null), vocabulary, ct);
        if (duplicates.Count > 0 && !request.AcknowledgeDuplicates) return new(null, duplicates, null);

        await using var transaction = await connection.BeginTransactionAsync(ct);
        var businessId = ids.NewId();
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.businesses (id, display_name, display_name_kn, legal_name, slug, description, source,
              verification_status, publication_status, management_status, primary_category_id, website_url,
              created_by, duplicate_acknowledged_at)
            VALUES (@businessId, @DisplayName, @DisplayNameKn, @LegalName, @slug, @Description, 'FIRST_PARTY',
              'UNVERIFIED', 'DRAFT', 'NEVER_MANAGED', @PrimaryCategoryId, @Website, @caller,
              CASE WHEN @acknowledged THEN now() END)
            """, new
        {
            businessId, fields.Value.DisplayName, fields.Value.DisplayNameKn, fields.Value.LegalName,
            slug = SlugOf(fields.Value.DisplayName, businessId), fields.Value.Description,
            fields.Value.PrimaryCategoryId, fields.Value.Website, caller, acknowledged = duplicates.Count > 0
        }, transaction, cancellationToken: ct));
        await WriteCategoriesAsync(new DraftWrite(connection, transaction, businessId, fields.Value), ct);
        await outbox.WriteAsync(connection, transaction, ProviderEvents.BusinessCreated, BusinessAggregate,
            businessId, new BusinessCreatedPayload(businessId, caller), correlationId, actorUserId: caller);
        await transaction.CommitAsync(ct);

        return new(await ReadDraftAsync(connection, caller, businessId, ct), null, null);
    }

    /// <summary>API-40.4 GET: the caller's own draft, else 404.</summary>
    public async Task<Result<BusinessDto>> GetAsync(Guid caller, Guid businessId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        return await ReadDraftAsync(connection, caller, businessId, ct) is { } draft
            ? Result<BusinessDto>.Ok(draft)
            : Result<BusinessDto>.Fail(ProviderErrors.NotFound);
    }

    /// <summary>
    /// API-40.4 PATCH on the caller's own draft, at the version they read (If-Match). A draft is never public, so
    /// the change publishes nothing (PROV-02.1).
    /// </summary>
    public async Task<Result<BusinessDto>> UpdateAsync(DraftUpdate update, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var current = (await connection.QuerySingleOrDefaultAsync<DraftRow>(new CommandDefinition(
            SelectDraft + " FOR UPDATE OF business", new { businessId = update.BusinessId, caller = update.Caller },
            transaction, cancellationToken: ct)))?.ToDto();
        if (current is null) return Result<BusinessDto>.Fail(ProviderErrors.NotFound);
        if (current.Version != update.Version) return Result<BusinessDto>.Fail(ProviderErrors.VersionConflict);

        var fields = BusinessFieldRules.Check(Merge(current, update.Request), await vocabularySource.GetAsync(ct));
        if (!fields.IsSuccess) return Result<BusinessDto>.Fail(fields.Error);
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.businesses
            SET display_name = @DisplayName, display_name_kn = @DisplayNameKn, legal_name = @LegalName,
                description = @Description, primary_category_id = @PrimaryCategoryId, website_url = @Website
            WHERE id = @businessId
            """, new
        {
            businessId = update.BusinessId, fields.Value.DisplayName, fields.Value.DisplayNameKn,
            fields.Value.LegalName,
            fields.Value.Description, fields.Value.PrimaryCategoryId, fields.Value.Website
        }, transaction, cancellationToken: ct));
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM provider.business_categories WHERE business_id = @businessId",
            new { businessId = update.BusinessId }, transaction, cancellationToken: ct));
        await WriteCategoriesAsync(new DraftWrite(connection, transaction, update.BusinessId, fields.Value), ct);
        await transaction.CommitAsync(ct);

        return Result<BusinessDto>.Ok((await ReadDraftAsync(connection, update.Caller, update.BusinessId, ct))!);
    }

    /// <summary>
    /// API-40.1: the businesses the caller works on, newest first. Until ST-052 approves a claim nobody holds a
    /// business role, so these are the caller's drafts. TODO(R0, ST-052): add businesses where the caller has a role.
    /// </summary>
    public async Task<IReadOnlyList<MyBusinessDto>> ListMineAsync(Guid caller, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var rows = await connection.QueryAsync<MyBusinessRow>(new CommandDefinition("""
            SELECT business.id, business.display_name AS name, business.verification_status AS verificationStatus,
                   business.publication_status AS publicationStatus, business.management_status AS managementStatus,
                   (SELECT count(*) FROM provider.branches branch
                    WHERE branch.business_id = business.id AND branch.archived_at IS NULL)::int AS branchCount
            FROM provider.businesses business
            WHERE business.created_by = @caller AND business.publication_status = 'DRAFT'
              AND business.archived_at IS NULL
            ORDER BY business.id DESC
            LIMIT @limit
            """, new { caller, limit = MaximumDrafts }, cancellationToken: ct));
        return rows.Select(row => new MyBusinessDto(row.Id, row.Name, [DraftCreatorRole], row.VerificationStatus,
            row.PublicationStatus, row.ManagementStatus, row.BranchCount)).ToList();
    }

    /// <summary>The role shown for a draft's creator, who has no business role until verification.</summary>
    public const string DraftCreatorRole = "DRAFT_CREATOR";

    /// <summary>The most drafts listed; nobody reaches it in normal use, but the list stays bounded.</summary>
    public const int MaximumDrafts = 50;

    private static Result<DuplicateQuery> DuplicateQueryOf(Guid caller, DuplicateCheckRequest request)
    {
        var name = request.Name?.Trim();
        if (name is null || name.Length is < 2 or > BusinessFieldRules.MaximumNameLength)
            return Result<DuplicateQuery>.Fail(ProviderErrors.Validation("name must be 2 to 120 characters."));
        if (request.Lat.HasValue != request.Lon.HasValue
            || request.Lat is < -90 or > 90 || request.Lon is < -180 or > 180)
            return Result<DuplicateQuery>.Fail(
                ProviderErrors.Validation("lat and lon must be given together and in range."));
        var phone = IndianPhone.ToE164(request.Phone);
        if (request.Phone is not null && phone is null)
            return Result<DuplicateQuery>.Fail(ProviderErrors.Validation("phone must be an Indian phone number."));
        return Result<DuplicateQuery>.Ok(new DuplicateQuery(caller, name, phone, request.Lat, request.Lon));
    }

    private async Task<BusinessDto?> ReadDraftAsync(Npgsql.NpgsqlConnection connection, Guid caller,
        Guid businessId, CancellationToken ct) =>
        (await connection.QuerySingleOrDefaultAsync<DraftRow>(new CommandDefinition(SelectDraft,
            new { businessId, caller }, cancellationToken: ct)))?.ToDto();

    private static async Task WriteCategoriesAsync(DraftWrite write, CancellationToken ct) =>
        await write.Connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.business_categories (business_id, category_id, is_primary)
            SELECT @businessId, category_id, category_id = @primaryCategoryId
            FROM unnest(@categoryIds) AS category_id
            """, new
        {
            businessId = write.BusinessId, primaryCategoryId = write.Fields.PrimaryCategoryId,
            categoryIds = write.Fields.CategoryIds.ToArray()
        }, write.Transaction, cancellationToken: ct));

    // A new primary without a new list replaces the old primary in the list, rather than keeping it as a secondary
    // category the user never chose.
    private static BusinessFields Merge(BusinessDto current, UpdateBusinessRequest request) => new(
        request.DisplayName ?? current.DisplayName,
        request.DisplayNameKn ?? current.DisplayNameKn,
        request.LegalName ?? current.LegalName,
        request.PrimaryCategoryId ?? current.PrimaryCategoryId,
        request.CategoryIds ?? current.CategoryIds
            .Where(id => request.PrimaryCategoryId is null || id != current.PrimaryCategoryId).ToList(),
        request.Description ?? current.Description,
        request.Website ?? current.Website);

    /// <summary>
    /// A unique slug for a draft: the name's ASCII letters and digits, then part of the id. A draft is never public,
    /// so the slug only has to be unique; publishing may choose a better one (ST-053).
    /// </summary>
    private static string SlugOf(string name, Guid id)
    {
        var words = new StringBuilder();
        foreach (var character in name.ToLowerInvariant())
            words.Append(char.IsAsciiLetterOrDigit(character) ? character : '-');
        var stem = string.Join('-', words.ToString().Split('-', StringSplitOptions.RemoveEmptyEntries));
        stem = stem.Length == 0 ? "business" : stem[..Math.Min(stem.Length, 60)].TrimEnd('-');
        return $"{stem}-{id.ToString("N")[^8..]}";
    }

    private sealed record DraftWrite(Npgsql.NpgsqlConnection Connection, Npgsql.NpgsqlTransaction Transaction,
        Guid BusinessId, BusinessFields Fields);

    // Properties, not a constructor: Dapper reports an array column as System.Array, which matches no constructor.
    private sealed record DraftRow
    {
        public Guid Id { get; init; }
        public required string DisplayName { get; init; }
        public string? DisplayNameKn { get; init; }
        public string? LegalName { get; init; }
        public Guid PrimaryCategoryId { get; init; }
        public Guid[] CategoryIds { get; init; } = [];
        public string? Description { get; init; }
        public string? Website { get; init; }
        public required string VerificationStatus { get; init; }
        public required string PublicationStatus { get; init; }
        public required string ManagementStatus { get; init; }
        public int Version { get; init; }

        public BusinessDto ToDto() => new(Id, DisplayName, DisplayNameKn, LegalName, PrimaryCategoryId, CategoryIds,
            Description, Website, VerificationStatus, PublicationStatus, ManagementStatus, Version);
    }

    private sealed record MyBusinessRow(Guid Id, string Name, string VerificationStatus, string PublicationStatus,
        string ManagementStatus, int BranchCount);
}

/// <summary>An API-40.4 PATCH: who, which draft, the version they read, and the change.</summary>
public sealed record DraftUpdate(Guid Caller, Guid BusinessId, int Version, UpdateBusinessRequest Request);
