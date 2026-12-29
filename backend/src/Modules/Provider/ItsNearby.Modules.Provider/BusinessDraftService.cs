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
/// Creating a draft business and checking for duplicates first (API-40.2, API-40.3, PROV-01.1, INV-04). Anyone signed
/// in may create one; it stays a DRAFT until a moderator verifies it (ST-052). Reading and changing a business,
/// draft or not, is <see cref="BusinessProfileService"/>'s (API-40.1, API-40.4; ST-053 slice b0).
/// </summary>
public sealed class BusinessDraftService(IDbConnectionFactory database, ISearchVocabularySource vocabularySource,
    IIdGenerator ids, OutboxWriter outbox, ClosedCategories closedCategories)
{
    private const string BusinessAggregate = "Business";

    // The draft just created, read back in the create's answer. Who may read it later is ProviderScope's rule, through
    // BusinessProfileService (ST-053 design §18 F1).
    private const string SelectCreated = """
        SELECT business.id, business.display_name AS displayName, business.display_name_kn AS displayNameKn,
               business.legal_name AS legalName, business.primary_category_id AS primaryCategoryId,
               ARRAY(SELECT category.category_id FROM provider.business_categories category
                     WHERE category.business_id = business.id ORDER BY category.is_primary DESC, category.category_id)
                 AS categoryIds,
               business.description, business.website_url AS website,
               business.verification_status AS verificationStatus, business.publication_status AS publicationStatus,
               business.management_status AS managementStatus, business.version
        FROM provider.businesses business
        WHERE business.id = @businessId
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
        if ((await closedCategories.ReadAsync(ct)).RefusalOf(fields.Value.CategoryIds) is { } closed)
            return new(null, null, closed);

        await using var connection = await database.OpenAsync(ct);
        var duplicates = await DuplicateFinder.FindAsync(connection,
            new DuplicateQuery(caller, fields.Value.DisplayName, null, null, null), vocabulary, ct);
        if (duplicates.Count > 0 && !request.AcknowledgeDuplicates) return new(null, duplicates, null);

        await using var transaction = await connection.BeginTransactionAsync(ct);
        var businessId = ids.NewId();
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO provider.businesses (id, display_name, display_name_kn, legal_name, slug, description, source,
              verification_status, publication_status, management_status, primary_category_id, website_url,
              website_asked_at, website_asked_by, created_by, duplicate_acknowledged_at)
            VALUES (@businessId, @DisplayName, @DisplayNameKn, @LegalName, @slug, @Description, 'FIRST_PARTY',
              'UNVERIFIED', 'DRAFT', 'NEVER_MANAGED', @PrimaryCategoryId, @Website,
              CASE WHEN @Website::text IS NOT NULL THEN now() END,
              CASE WHEN @Website::text IS NOT NULL THEN @caller END, @caller,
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

        return new(await ReadCreatedAsync(connection, businessId, ct), null, null);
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

    private static async Task<BusinessDto> ReadCreatedAsync(Npgsql.NpgsqlConnection connection, Guid businessId,
        CancellationToken ct) =>
        (await connection.QuerySingleAsync<DraftRow>(new CommandDefinition(SelectCreated, new { businessId },
            cancellationToken: ct))).ToDto();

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
}
