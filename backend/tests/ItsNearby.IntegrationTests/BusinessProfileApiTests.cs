using System.Net;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>
/// ST-053 slice b0 (API-40.1, API-40.4; design §17.2, §21.2 as amended by §18–§22; DEC-055): the business for everyone
/// who runs it. Any ACTIVE role reads it, the owner changes it, and a verified business's rename waits for staff.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BusinessProfileApiTests(PostgresFixture database) : BusinessProfileTestBase(database)
{
    [Fact]
    public async Task A_branch_manager_cannot_change_the_business()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var manager = await host.SignInAsUserAsync();
        await GrantAsync(manager.UserId, "BRANCH_MANAGER", ready.BusinessId.ToString(), ready.BranchId);

        var response = await PatchAsync(host, manager.Token, ready.BusinessId,
            await BusinessVersionAsync(ready.BusinessId), new { description = "Mine" });

        await AssertNotFoundAsync(response, "No such business.");
    }

    [Fact]
    public async Task A_verified_business_s_change_goes_out_for_each_published_branch_and_is_audited()
    {
        // 03 §4 API-40.4, architect §18 q1, F2, F4: one BranchUpdated[business] for each PUBLISHED branch, none for a
        // draft branch, at the branch's own version; the audit names the fields, never a value (§22.4).
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var draftBranchId = await StorefrontOfAsync(host, ready.Owner.Token, ready.BusinessId);
        var branchVersion = await BranchVersionAsync(ready.BranchId);
        var before = (await EventsAsync(ready.BranchId)).Count;

        var changed = await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId,
            new { description = "Blouses and alterations", website = "https://meera.example.in" });

        var events = (await EventsAsync(ready.BranchId)).Skip(before).ToList();
        var updated = Assert.Single(events);
        Assert.Equal(["business"], updated.ChangedFields);
        Assert.Equal(("PUBLISHED", branchVersion), (updated.Status, updated.SourceVersion));
        Assert.Empty(await EventsAsync(draftBranchId));
        Assert.Equal(branchVersion, await BranchVersionAsync(ready.BranchId));
        Assert.Equal("Blouses and alterations", changed.GetProperty("description").GetString());
        var audit = Assert.Single(await AuditRowsAsync("BUSINESS_PROFILE_CHANGED", ready.BusinessId));
        Assert.Equal("{\"fields\": [\"DESCRIPTION\", \"WEBSITE\"]}", audit.Diff);
        Assert.Equal(ready.Owner.UserId, audit.ActorId);
    }

    [Fact]
    public async Task No_field_value_reaches_the_audit_or_the_events()
    {
        // ARC-09.1, OPS-01.1, design §22.4, security §19's table: every action this route audits, and every event it
        // writes, holds field codes and ids only. A value would be the legal name (personal data) or the owner's text.
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var publicName = await ScalarAsync<string>("SELECT display_name FROM provider.businesses WHERE id = @id",
            ready.BusinessId);
        string[] values = ["Meera Sundaram", "Blouses stitched", "https://meera-audit.example.in", "Meera Couture",
            "ಮೀರಾ ಕುಟೂರ್"];

        await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId,
            new { legalName = values[0], description = values[1], website = values[2] });
        await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId,
            new { displayName = values[3], displayNameKn = values[4] });
        await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId, new { displayName = publicName });

        await using var connection = await Database.DataSource.OpenConnectionAsync();
        var diffs = (await connection.QueryAsync<string>("""
            SELECT action || ' ' || coalesce(diff::text, '') FROM admin.audit_events
            WHERE business_id = @id AND (action LIKE 'BUSINESS_PROFILE%' OR action LIKE 'BUSINESS_RENAME%')
            """, new { id = ready.BusinessId })).ToList();
        var payloads = (await connection.QueryAsync<string>("""
            SELECT payload::text FROM platform.outbox_events WHERE payload ->> 'businessId' = @id::text
            """, new { id = ready.BusinessId })).ToList();
        Assert.Equal(3, diffs.Count);
        Assert.NotEmpty(payloads);
        Assert.All(diffs.Concat(payloads), text => Assert.DoesNotContain(values,
            value => text.Contains(value, StringComparison.OrdinalIgnoreCase)));
    }

    [Fact]
    public async Task A_verified_business_s_rename_waits_and_changes_nothing_public()
    {
        // DEC-055: the names wait for staff; the public row, search's view and the events keep the old name.
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var publicName = await ScalarAsync<string>("SELECT display_name FROM provider.businesses WHERE id = @id",
            ready.BusinessId);
        var before = (await EventsAsync(ready.BranchId)).Count;

        var renamed = await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId,
            new { displayName = "Meera Couture", displayNameKn = "ಮೀರಾ ಕುಟೂರ್" });

        Assert.Equal(publicName, renamed.GetProperty("displayName").GetString());
        var pending = renamed.GetProperty("pendingName");
        Assert.Equal(("Meera Couture", "ಮೀರಾ ಕುಟೂರ್"), (pending.GetProperty("displayName").GetString(),
            pending.GetProperty("displayNameKn").GetString()));
        Assert.Equal(publicName, await ScalarAsync<string>(
            "SELECT business_name FROM provider.v_public_branches WHERE branch_id = @id", ready.BranchId));
        Assert.Equal(before, (await EventsAsync(ready.BranchId)).Count);
        var audit = Assert.Single(await AuditRowsAsync("BUSINESS_RENAME_REQUESTED", ready.BusinessId));
        Assert.Equal("{\"fields\": [\"DISPLAY_NAME\", \"DISPLAY_NAME_KN\"]}", audit.Diff);
        Assert.Empty(await AuditRowsAsync("BUSINESS_PROFILE_CHANGED", ready.BusinessId));
    }

    [Fact]
    public async Task A_rename_with_another_change_writes_both_audit_rows_under_one_correlation_id()
    {
        // Developer lessons (one action is one audit event): both rows of one PATCH share its correlation id.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);

        await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId,
            new { displayName = "Meera Couture", description = "Blouses" });

        var correlationIds = (await ScalarsAsync("""
            SELECT correlation_id FROM admin.audit_events WHERE target_id = @id
              AND action IN ('BUSINESS_PROFILE_CHANGED', 'BUSINESS_RENAME_REQUESTED')
            """, ready.BusinessId)).ToList();
        Assert.Equal(2, correlationIds.Count);
        Assert.Single(correlationIds.Distinct());
    }

    private async Task<IEnumerable<Guid>> ScalarsAsync(string sql, Guid id)
    {
        await using var connection = await Database.DataSource.OpenConnectionAsync();
        return await connection.QueryAsync<Guid>(sql, new { id });
    }

    [Fact]
    public async Task A_listed_business_that_is_no_longer_verified_still_has_its_rename_reviewed()
    {
        // Architect hook review of c5ce6afc, security S-21: only an open draft stores a rename at once.
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var publicName = await ScalarAsync<string>("SELECT display_name FROM provider.businesses WHERE id = @id",
            ready.BusinessId);
        await ExecuteAsync("UPDATE provider.businesses SET verification_status = 'REVOKED' WHERE id = @id",
            ready.BusinessId);

        var renamed = await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId, new { displayName = "Famous Co" });

        Assert.Equal(publicName, renamed.GetProperty("displayName").GetString());
        Assert.Equal("Famous Co", renamed.GetProperty("pendingName").GetProperty("displayName").GetString());
        Assert.Single(await AuditRowsAsync("BUSINESS_RENAME_REQUESTED", ready.BusinessId));
    }

    [Fact]
    public async Task A_second_rename_replaces_the_first_and_the_public_name_withdraws_it()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var publicName = await ScalarAsync<string>("SELECT display_name FROM provider.businesses WHERE id = @id",
            ready.BusinessId);
        await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId, new { displayName = "Meera Couture" });

        var kept = await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId, new { description = "Blouses" });
        var replaced = await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId,
            new { displayName = "Meera Designs" });
        var withdrawn = await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId,
            new { displayName = publicName });

        Assert.Equal("Meera Couture", kept.GetProperty("pendingName").GetProperty("displayName").GetString());
        Assert.Equal("Meera Designs", replaced.GetProperty("pendingName").GetProperty("displayName").GetString());
        Assert.False(withdrawn.TryGetProperty("pendingName", out _));
        Assert.Equal(2, (await AuditRowsAsync("BUSINESS_RENAME_REQUESTED", ready.BusinessId)).Count);
        var withdrawal = Assert.Single(await AuditRowsAsync("BUSINESS_RENAME_WITHDRAWN", ready.BusinessId));
        Assert.Equal("{\"fields\": [\"DISPLAY_NAME\"]}", withdrawal.Diff);
        Assert.Equal(0, await ScalarAsync<int>("""
            SELECT num_nonnulls(pending_display_name, pending_display_name_kn, name_review_since,
                                name_review_requested_by)
            FROM provider.businesses WHERE id = @id
            """, ready.BusinessId));
    }

    [Fact]
    public async Task A_draft_s_rename_is_stored_at_once_and_nothing_is_audited()
    {
        await using var host = Host();
        var creator = await host.SignInAsync();
        var businessId = Guid.Parse(await host.CreateDraftAsync(creator, "Asha Stores"));

        var renamed = await PatchOkAsync(host, creator, businessId, new { displayName = "Asha General Stores" });

        Assert.Equal("Asha General Stores", renamed.GetProperty("displayName").GetString());
        Assert.False(renamed.TryGetProperty("pendingName", out _));
        Assert.Equal(["DRAFT_CREATOR"], Strings(renamed.GetProperty("roles")));
        Assert.Empty(await AuditRowsAsync("BUSINESS_RENAME_REQUESTED", businessId));
    }

    [Theory]
    [InlineData("SUSPENDED")]
    [InlineData("PERMANENTLY_CLOSED")]
    public async Task A_suspended_or_permanently_closed_business_cannot_be_changed(string operationalStatus)
    {
        // Security S-15.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await ExecuteAsync(operationalStatus == "SUSPENDED"
            ? Suspensions.OfBusiness
            : $"UPDATE provider.businesses SET operational_status = '{operationalStatus}' WHERE id = @id",
            ready.BusinessId);

        var response = await PatchAsync(host, ready.Owner.Token, ready.BusinessId,
            await BusinessVersionAsync(ready.BusinessId), new { description = "Still here" });

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity, "invalid_state_transition");
    }

    [Fact]
    public async Task A_json_null_keeps_the_stored_value()
    {
        // API-40.4 has no way to clear a field (ST-050, 0058's header): null and a missing key both keep it.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId,
            new { description = "Blouses", website = "https://meera.example.in" });

        var kept = await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId,
            new { description = (string?)null, website = (string?)null, displayNameKn = (string?)null });

        Assert.Equal(("Blouses", "https://meera.example.in"), (kept.GetProperty("description").GetString(),
            kept.GetProperty("website").GetString()));
    }

    [Fact]
    public async Task A_change_at_an_old_version_is_refused()
    {
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        var version = await BusinessVersionAsync(ready.BusinessId);
        await PatchOkAsync(host, ready.Owner.Token, ready.BusinessId, new { description = "First" });

        var response = await PatchAsync(host, ready.Owner.Token, ready.BusinessId, version,
            new { description = "Second" });

        await AssertProblemAsync(response, HttpStatusCode.PreconditionFailed, "version_conflict");
    }

    [Fact]
    public async Task Stored_text_the_rules_now_refuse_blocks_an_edit_of_another_field()
    {
        // Architect §18 F6 (developer lessons: a stricter validator meets the rows the old one let in): the error
        // names the field that holds the text, so the owner can fix it.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);
        await ExecuteAsync("UPDATE provider.businesses SET description = 'Call ９８４５０１２３４５' WHERE id = @id",
            ready.BusinessId);

        var response = await PatchAsync(host, ready.Owner.Token, ready.BusinessId,
            await BusinessVersionAsync(ready.BusinessId), new { website = "https://meera.example.in" });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = await ProviderApiTestHost.JsonAsync(response);
        Assert.Equal("contact_details_not_allowed", problem.GetProperty("code").GetString());
        Assert.StartsWith("description ", problem.GetProperty("detail").GetString());
        // Slice b (AC-b7): errors[] names the field, so the web shows it under the description.
        var error = Assert.Single(problem.GetProperty("errors").EnumerateArray().ToList());
        Assert.Equal(("description", "contact_details_not_allowed"),
            (error.GetProperty("field").GetString(), error.GetProperty("code").GetString()));
        // Security review S-29: the answer doesn't repeat the stored number.
        Assert.All(new[] { problem.GetProperty("detail"), error.GetProperty("message") }, text =>
            Assert.DoesNotContain("９８４５０", text.GetString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_field_the_rules_refuse_is_named_in_errors()
    {
        // Slice b (AC-b7): a 400 names its field and code, as the 422 does.
        await using var host = Host();
        var ready = await ReadyBranchAsync(host);

        var response = await PatchAsync(host, ready.Owner.Token, ready.BusinessId,
            await BusinessVersionAsync(ready.BusinessId), new { website = "http://meera.example.in" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await ProviderApiTestHost.JsonAsync(response);
        Assert.Equal("validation_failed", problem.GetProperty("code").GetString());
        var error = Assert.Single(problem.GetProperty("errors").EnumerateArray().ToList());
        Assert.Equal(("website", "https_required"),
            (error.GetProperty("field").GetString(), error.GetProperty("code").GetString()));
        // Security review S-29: the answer doesn't repeat the link that was sent.
        Assert.All(new[] { problem.GetProperty("detail"), error.GetProperty("message") }, text =>
            Assert.DoesNotContain("meera.example.in", text.GetString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_branch_published_while_the_change_waits_for_the_lock_is_told()
    {
        // Architect §18 F3 (CS-48): the published branches are read after the business lock is granted, so a branch
        // published by a commit the change waited for gets its BranchUpdated[business].
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var laterId = await StorefrontOfAsync(host, ready.Owner.Token, ready.BusinessId);
        var version = await BusinessVersionAsync(ready.BusinessId);
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("SELECT 1 FROM provider.businesses WHERE id = @id FOR UPDATE",
            new { id = ready.BusinessId }, transaction);

        var change = PatchAsync(host, ready.Owner.Token, ready.BusinessId, version, new { description = "New" });
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, holder.ProcessID));
        await holder.ExecuteAsync("UPDATE provider.branches SET status = 'PUBLISHED' WHERE id = @id",
            new { id = laterId }, transaction);
        await transaction.CommitAsync();

        Assert.Equal(HttpStatusCode.OK, (await change).StatusCode);
        Assert.Equal(["business"], Assert.Single(await EventsAsync(laterId)).ChangedFields);
    }

    [Fact]
    public async Task A_role_revoked_while_the_change_waits_for_the_lock_writes_nothing()
    {
        // Security S-16, architect §18 F1: the permission is checked again on the locked row.
        await using var host = Host();
        var ready = await PublishedBranchAsync(host);
        var version = await BusinessVersionAsync(ready.BusinessId);
        await using var holder = await Database.DataSource.OpenConnectionAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await holder.ExecuteAsync("SELECT 1 FROM provider.businesses WHERE id = @id FOR UPDATE",
            new { id = ready.BusinessId }, transaction);

        var change = PatchAsync(host, ready.Owner.Token, ready.BusinessId, version, new { description = "Late" });
        Assert.True(await DatabaseLocks.WaitUntilBlockedByAsync(Database.DataSource, holder.ProcessID));
        await holder.ExecuteAsync("UPDATE identity.role_assignments SET status = 'REVOKED' WHERE business_id = @id",
            new { id = ready.BusinessId }, transaction);
        await transaction.CommitAsync();

        await AssertNotFoundAsync(await change, "No such business.");
        Assert.Equal(version, await BusinessVersionAsync(ready.BusinessId));
        Assert.Empty(await AuditRowsAsync("BUSINESS_PROFILE_CHANGED", ready.BusinessId));
    }
}
