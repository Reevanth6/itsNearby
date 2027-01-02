using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Modules.Admin.Contracts;
using ItsNearby.Modules.Identity.Contracts;
using ItsNearby.Modules.Provider.Contracts;
using ItsNearby.Modules.Taxonomy.Contracts;
using ItsNearby.SharedKernel;
using Microsoft.AspNetCore.Http;
using Npgsql;

namespace ItsNearby.Modules.Provider;

/// <summary>What <see cref="BusinessProfileService"/> needs besides its stores (CS-13).</summary>
public sealed record BusinessProfileDependencies(ISearchVocabularySource Vocabulary, IProviderRoles Roles,
    OperationalStatusRecorders Recorders, BranchEventWriter BranchEvents, ClosedCategories ClosedCategories);

/// <summary>
/// The business as the people who run it read and change it (API-40.1, API-40.4; ST-053 design §17.2, §21.2, as
/// amended by §18–§22; DEC-055). Who may read or change it is <see cref="ProviderScope"/>'s answer (architect §18 F1):
/// any ACTIVE role, or the creator of an open draft nobody owns, may read it; <c>business.profile.edit</c> may change
/// it. Anyone else gets 404 (API-04.2).
/// </summary>
public sealed class BusinessProfileService(IDbConnectionFactory database, ProviderScope scope,
    BusinessProfileDependencies dependencies)
{
    private const string BusinessAggregate = "Business";

    /// <summary>The most businesses API-40.1 lists: nobody reaches it in normal use, but the list stays bounded.
    /// </summary>
    public const int MaximumListed = 50;

    // Architect §18 F5: Identity's role rows are bounded too; ten roles a business at most is far above real use.
    private const int MaximumRoleRows = MaximumListed * 10;

    public static readonly Error BusinessNotFound = new(ErrorCodes.NotFound, "No such business.",
        StatusCodes.Status404NotFound);

    /// <summary>
    /// API-40.1 (ST-053 design §17.2): the businesses where the caller holds an ACTIVE role, and the open drafts they
    /// created that nobody owns (<see cref="ProviderScope"/>'s creator rule, architect §18 F1), by name. Each part is
    /// bounded first: the 50 first by name of their union are among the role holdings and the 50 drafts first by name.
    /// </summary>
    public async Task<IReadOnlyList<MyBusinessDto>> ListAsync(Guid caller, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var holdings = await dependencies.Roles.BusinessesWithRolesAsync(connection, null, caller, MaximumRoleRows,
            ct);
        var draftIds = await OpenDraftIdsAsync(connection, caller, ct);
        var owned = await dependencies.Roles.OwnedAmongAsync(connection, draftIds, ct);
        var rows = await connection.QueryAsync<ListedBusinessRow>(new CommandDefinition("""
            SELECT business.id, business.display_name AS name, business.display_name_kn AS nameKn,
                   business.verification_status AS verificationStatus,
                   business.publication_status AS publicationStatus, business.management_status AS managementStatus,
                   business.operational_status AS operationalStatus,
                   (SELECT count(*) FROM provider.branches branch
                    WHERE branch.business_id = business.id AND branch.archived_at IS NULL)::int AS branchCount
            FROM provider.businesses business
            WHERE business.archived_at IS NULL AND business.id = ANY(@businessIds)
            ORDER BY business.display_name, business.id
            LIMIT @limit
            """, new
        {
            businessIds = holdings.Select(holding => holding.BusinessId)
                .Concat(draftIds.Where(draftId => !owned.Contains(draftId))).Distinct().ToArray(),
            limit = MaximumListed
        }, cancellationToken: ct));
        return rows.Select(row => row.ToDto(RoleNamesOf(holdings.Where(holding => holding.BusinessId == row.Id)
            .Select(holding => holding.Role)))).ToList();
    }

    /// <summary>The caller's open drafts (the creator rule's business facts), the first by name.</summary>
    private static async Task<IReadOnlyList<Guid>> OpenDraftIdsAsync(NpgsqlConnection connection, Guid caller,
        CancellationToken ct) =>
        (await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT business.id FROM provider.businesses business
            WHERE business.created_by = @caller AND business.publication_status = @draft
              AND business.verification_status <> ALL(@ending) AND business.archived_at IS NULL
            ORDER BY business.display_name, business.id
            LIMIT @limit
            """, new
        {
            caller,
            draft = BusinessPublicationStatuses.Draft,
            ending = ProviderScope.CreatorEndingVerifications,
            limit = MaximumListed
        }, cancellationToken: ct))).ToList();

    /// <summary>API-40.4 GET: the business, for any role holder or an open draft's creator; else 404.</summary>
    public async Task<Result<ProviderBusinessDto>> GetAsync(Guid caller, Guid businessId, CancellationToken ct)
    {
        await using var connection = await database.OpenAsync(ct);
        var row = await BusinessProfileRow.ReadAsync(connection, null, businessId, ct);
        return row is not null && await AnswerAsync(connection, null, caller, row, ct) is { } business
            ? Result<ProviderBusinessDto>.Ok(business)
            : Result<ProviderBusinessDto>.Fail(BusinessNotFound);
    }

    /// <summary>
    /// API-40.4 PATCH at the version read (If-Match). In one transaction (CS-47): the business locked <c>FOR NO KEY
    /// UPDATE</c> and no branch (the lock order of every branch write, CS-45), the permission and version checked again
    /// on the locked row, the merged fields checked, one UPDATE (the version moves once), the categories, the audit
    /// rows and, once the business is past its private draft and its public fields changed,
    /// <c>BranchUpdated[business]</c> for each published branch. The answer is read in the same transaction, from the
    /// row it changed.
    /// </summary>
    public async Task<Result<ProviderBusinessDto>> UpdateAsync(BusinessProfileUpdate update, CancellationToken ct)
    {
        var closedCategories = await dependencies.ClosedCategories.ReadAsync(ct);
        await using var connection = await database.OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var write = new BusinessWrite(connection, transaction, update);
        var planned = await PlanAsync(write, closedCategories, ct);
        if (!planned.IsSuccess) return Result<ProviderBusinessDto>.Fail(planned.Error);
        await ApplyAsync(write, planned.Value, ct);
        // The row is locked and the caller holds business.profile.edit on it, so both reads find it.
        var changed = (await BusinessProfileRow.ReadAsync(connection, transaction, update.BusinessId, ct))!;
        var answer = (await AnswerAsync(connection, transaction, update.Caller, changed, ct))!;
        await transaction.CommitAsync(ct);
        return Result<ProviderBusinessDto>.Ok(answer);
    }

    /// <summary>Security S-15: a permanent closure is one-way for the owner.</summary>
    public static readonly Error NotEditable = new(ErrorCodes.InvalidStateTransition,
        "This business can't be changed here. Contact support.", StatusCodes.Status422UnprocessableEntity);

    private async Task<Result<PlannedChange>> PlanAsync(BusinessWrite write, ClosedCategoryCheck closedCategories,
        CancellationToken ct)
    {
        var (connection, transaction, update) = write;
        var row = await BusinessProfileRow.ReadAsync(connection, transaction, update.BusinessId, ct);
        if (row is null || !await scope.AllowsAsync(connection, transaction,
                new ScopeCheck(update.Caller, row.ToScoped(), null, ProviderPermissions.BusinessProfileEdit), ct))
            return Result<PlannedChange>.Fail(BusinessNotFound);
        if (row.OperationalStatus == OperationalStatuses.Suspended)
            return Result<PlannedChange>.Fail(ProviderErrors.Suspended);
        if (row.Version != update.Version) return Result<PlannedChange>.Fail(ProviderErrors.VersionConflict);
        if (row.OperationalStatus == OperationalStatuses.PermanentlyClosed)
            return Result<PlannedChange>.Fail(NotEditable);

        var current = row.Fields();
        var waiting = row.Waiting();
        // Security S-13 / architect §18 F6: the whole merged business is checked, the waiting names in place of the
        // public ones, so no edit stores or republishes text the rules refuse. Of the website and the categories, only
        // what is new.
        var fields = BusinessFieldRules.Check(Merge(current, waiting, update.Request),
            await dependencies.Vocabulary.GetAsync(ct),
            keptWebsite: current.Website, keptCategories: current.CategoryIds);
        if (!fields.IsSuccess) return Result<PlannedChange>.Fail(fields.Error);
        // ST-064: only what this change adds; a category closed since the business entered it doesn't stop other edits.
        if (closedCategories.RefusalOf(fields.Value.CategoryIds.Except(current.CategoryIds)) is { } closed)
            return Result<PlannedChange>.Fail(closed);
        var namesNeedReview = !row.IsPrivateDraft;
        return Result<PlannedChange>.Ok(new PlannedChange(row.Id,
            BusinessProfilePlanner.Plan(current, waiting, fields.Value, namesNeedReview), namesNeedReview,
            EndsWebsite: row.ApprovedWebsite is not null && fields.Value.Website is null));
    }

    private async Task ApplyAsync(BusinessWrite write, PlannedChange change, CancellationToken ct)
    {
        await StoreAsync(write, change, ct);
        await TextHolds.CheckAsync(write.Connection, write.Transaction, ProviderTexts.Businesses,
            [change.BusinessId], ct);
        if (!change.NamesNeedReview) return;
        await AuditAsync(write, change.Plan, ct);
        // Architect §18 q1: the existing per-branch consumers (search, the web refresh) take the change.
        if (change.Plan.IsPublicChange || change.EndsWebsite)
            await dependencies.BranchEvents.WritePublishedBranchesAsync(write.Connection, write.Transaction,
                change.BusinessId, write.Update.Caller, ct);
    }

    /// <summary>
    /// One UPDATE of the business row, then its categories (DEC-055: a waiting rename in its own columns). A link that
    /// changes is asked for now; emptying it ends the approved one too (migration 0086's trigger), which staff can
    /// still read (ST-121 design §2, §3).
    /// </summary>
    private static async Task StoreAsync(BusinessWrite write, PlannedChange change, CancellationToken ct)
    {
        var stored = change.Plan.Stored;
        var pending = change.Plan.Pending;
        await write.Connection.ExecuteAsync(new CommandDefinition("""
            UPDATE provider.businesses
            SET display_name = @DisplayName, display_name_kn = @DisplayNameKn, legal_name = @LegalName,
                description = @Description, primary_category_id = @PrimaryCategoryId, website_url = @Website,
                pending_display_name = @pendingName, pending_display_name_kn = @pendingNameKn,
                name_review_since = CASE WHEN @pendingName::text IS NULL THEN NULL
                                         WHEN @isRequest::boolean THEN now() ELSE name_review_since END,
                name_review_requested_by = CASE WHEN @pendingName::text IS NULL THEN NULL
                                                WHEN @isRequest::boolean THEN @caller ELSE name_review_requested_by END,
                website_asked_at = CASE WHEN @Website::text IS NULL OR @Website = approved_website_url THEN NULL
                                        WHEN @Website IS DISTINCT FROM website_url THEN now()
                                        ELSE website_asked_at END,
                website_asked_by = CASE WHEN @Website::text IS NULL OR @Website = approved_website_url THEN NULL
                                        WHEN @Website IS DISTINCT FROM website_url THEN @caller
                                        ELSE website_asked_by END,
                previous_website_url = CASE WHEN @Website::text IS NULL AND approved_website_url IS NOT NULL
                                            THEN approved_website_url ELSE previous_website_url END,
                previous_website_ended_at = CASE WHEN @Website::text IS NULL AND approved_website_url IS NOT NULL
                                                 THEN now() ELSE previous_website_ended_at END
            WHERE id = @businessId
            """, new
        {
            stored.DisplayName, stored.DisplayNameKn, stored.LegalName, stored.Description, stored.PrimaryCategoryId,
            stored.Website, pendingName = pending?.DisplayName, pendingNameKn = pending?.DisplayNameKn,
            isRequest = change.Plan.Rename == RenameStep.Request, caller = write.Update.Caller,
            businessId = change.BusinessId
        }, write.Transaction, cancellationToken: ct));
        await write.Connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM provider.business_categories WHERE business_id = @businessId;
            INSERT INTO provider.business_categories (business_id, category_id, is_primary)
            SELECT @businessId, category_id, category_id = @primaryCategoryId
            FROM unnest(@categoryIds) AS category_id
            """, new
        {
            businessId = change.BusinessId,
            primaryCategoryId = stored.PrimaryCategoryId,
            categoryIds = stored.CategoryIds.ToArray()
        }, write.Transaction, cancellationToken: ct));
    }

    /// <summary>The audit rows of a business past its private draft (design §22.4): field codes only, never a value.
    /// </summary>
    private async Task AuditAsync(BusinessWrite write, BusinessProfilePlan plan, CancellationToken ct)
    {
        if (plan.ChangedFields.Count > 0)
            await WriteAuditAsync(write, AuditActions.BusinessProfileChanged, plan.ChangedFields, ct);
        if (plan.Rename == RenameStep.Request)
            await WriteAuditAsync(write, AuditActions.BusinessRenameRequested, plan.RenamedFields, ct);
        if (plan.Rename == RenameStep.Withdraw)
            await WriteAuditAsync(write, AuditActions.BusinessRenameWithdrawn, plan.RenamedFields, ct);
    }

    private Task WriteAuditAsync(BusinessWrite write, string action, IReadOnlyList<string> fields,
        CancellationToken ct)
    {
        var recorders = dependencies.Recorders;
        var businessId = write.Update.BusinessId;
        return recorders.Audit.WriteAsync(write.Connection, write.Transaction, new AuditEntry(action,
            AuditCategories.General, AuditTargets.Business, businessId,
            recorders.Actors.CurrentUser(write.Update.Caller), recorders.Actors.CurrentCorrelationId())
        {
            BusinessId = businessId, Diff = new { fields }
        }, ct);
    }

    /// <summary>The business as <paramref name="caller"/> may read it, or null when they have no access.</summary>
    private async Task<ProviderBusinessDto?> AnswerAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction,
        Guid caller, BusinessProfileRow row, CancellationToken ct)
    {
        var business = row.ToScoped();
        var reader = await scope.ReaderOfAsync(connection, transaction, caller, business, ct);
        if (reader is null) return null;
        var canEdit = await scope.AllowsAsync(connection, transaction,
            new ScopeCheck(caller, business, null, ProviderPermissions.BusinessProfileEdit), ct);
        var claimDraft = canEdit
            ? await ClaimListingDrafts.OfOwnerAsync(connection, transaction, caller, row.Id, ct)
            : null;
        return row.ToDto(RoleNamesOf(reader.Roles.Select(role => role.Role)), canEdit, claimDraft);
    }

    private static List<string> RoleNamesOf(IEnumerable<string> roles)
    {
        var names = roles.Distinct().Order(StringComparer.Ordinal).ToList();
        return names.Count == 0 ? [BusinessDraftService.DraftCreatorRole] : names;
    }

    // A new primary without a new list replaces the old primary in the list, rather than keeping it as a secondary
    // category the user never chose. Names not sent keep the waiting ones, if any (DEC-055).
    private static BusinessFields Merge(BusinessFields current, BusinessNames? waiting, UpdateBusinessRequest request)
        => new(
            request.DisplayName ?? waiting?.DisplayName ?? current.DisplayName,
            request.DisplayNameKn ?? (waiting is null ? current.DisplayNameKn : waiting.DisplayNameKn),
            request.LegalName ?? current.LegalName,
            request.PrimaryCategoryId ?? current.PrimaryCategoryId,
            request.CategoryIds ?? current.CategoryIds
                .Where(id => request.PrimaryCategoryId is null || id != current.PrimaryCategoryId).ToList(),
            request.Description ?? current.Description,
            request.Website ?? current.Website);

    private sealed record BusinessWrite(NpgsqlConnection Connection, NpgsqlTransaction Transaction,
        BusinessProfileUpdate Update);

    /// <summary>What a PATCH does; <c>EndsWebsite</c>: customers see a website now and won't after it.</summary>
    private sealed record PlannedChange(Guid BusinessId, BusinessProfilePlan Plan, bool NamesNeedReview,
        bool EndsWebsite);

    private sealed record ListedBusinessRow(Guid Id, string Name, string? NameKn, string VerificationStatus,
        string PublicationStatus, string ManagementStatus, string OperationalStatus, int BranchCount)
    {
        public MyBusinessDto ToDto(IReadOnlyList<string> roles) => new(Id, Name, NameKn, roles, VerificationStatus,
            PublicationStatus, ManagementStatus, OperationalStatus, BranchCount);
    }
}
