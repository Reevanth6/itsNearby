using System.Net;
using System.Text.Json;
using Dapper;

namespace ItsNearby.IntegrationTests;

/// <summary>A submitted claim with a document and a storefront photo, and who submitted it.</summary>
internal sealed record SubmittedClaim(Guid ClaimId, Guid CaseId, Guid ClaimantId, string ClaimantToken,
    string ClaimantPhone, IReadOnlyList<Guid> EvidenceIds);

/// <summary>A staff member's access token and user id.</summary>
internal sealed record StaffMember(string Token, Guid UserId, string Phone);

/// <summary>ST-052: the steps the staff queue's tests share (claims to review, staff to review them).</summary>
internal sealed class VerificationSteps(ProviderApiTestHost host, PostgresFixture database)
{
    private const string Verification = "/v1/admin/verification";
    public const string Cases = Verification + "/cases";
    public const string Summary = Verification + "/summary";
    public const string Gstin = "29ABCDE1234F1Z5";

    /// <summary>API-90.3: take, hand over or release a case.</summary>
    public static string AssignPath(Guid caseId) => $"{Verification}/{caseId}/assign";

    /// <summary>API-90.4: decide a case.</summary>
    public static string DecisionPath(Guid caseId) => $"{Verification}/{caseId}/decision";

    public string CasePath(SubmittedClaim claim) => $"{Cases}/{claim.CaseId}";

    public string EvidencePath(SubmittedClaim claim, int index) =>
        $"{Cases}/{claim.CaseId}/evidence/{claim.EvidenceIds[index]}";

    /// <summary>A MODERATOR, with a verified staff factor unless <paramref name="isVerified"/> is false.</summary>
    public async Task<StaffMember> StaffAsync(bool isVerified = true)
    {
        var (token, userId, phone) = await SignInAsync();
        await GrantStaffRoleAsync(userId);
        if (isVerified) await StaffFactorSteps.VerifiedAsync(database.DataSource, userId, host.Auth.Clock.UtcNow);
        return new StaffMember(token, userId, phone);
    }

    /// <summary>A PLATFORM_ADMIN, with a verified staff factor: decides CONFLICT, HIGH_RISK and APPEAL cases.</summary>
    public async Task<StaffMember> AdminAsync()
    {
        var (token, userId, phone) = await SignInAsync();
        await ExecuteAsync(
            "INSERT INTO identity.role_assignments (id, user_id, role) VALUES (@id, @userId, 'PLATFORM_ADMIN')",
            new { id = Guid.CreateVersion7(), userId });
        await StaffFactorSteps.VerifiedAsync(database.DataSource, userId, host.Auth.Clock.UtcNow);
        return new StaffMember(token, userId, phone);
    }

    /// <summary>The same staff member in a second session, verified too.</summary>
    public async Task<string> SecondSessionAsync(StaffMember member)
    {
        var signedIn = await host.Auth.SignInWithConsentsAsync(member.Phone);
        await StaffFactorSteps.VerifiedAsync(database.DataSource, member.UserId, host.Auth.Clock.UtcNow);
        return AuthTestHost.AccessTokenOf(signedIn);
    }

    public async Task<Guid> NewUserIdAsync() => (await SignInAsync()).UserId;

    /// <summary>
    /// A RECLAIM_UNMANAGED claim on Closed Plumbing, submitted; by a staff member if asked. Without a business-phone
    /// match it is HIGH_RISK (security review ST-052 S-2); with one, STANDARD.
    /// </summary>
    public async Task<SubmittedClaim> SubmittedClaimAsync(bool asStaff = false, bool withPhoneMatch = false)
    {
        var (token, userId, phone) = await SignInAsync();
        if (asStaff)
        {
            await GrantStaffRoleAsync(userId);
            await StaffFactorSteps.VerifiedAsync(database.DataSource, userId, host.Auth.Clock.UtcNow);
        }
        return await SubmitAsync((token, userId, phone), ProfileSeed.ClosedBusiness, "RECLAIM_UNMANAGED",
            withPhoneMatch);
    }

    /// <summary>A new user's claim on this business, submitted.</summary>
    public async Task<SubmittedClaim> SubmittedClaimOnAsync(Guid businessId, string claimType, bool withPhoneMatch) =>
        await SubmitAsync(await SignInAsync(), businessId.ToString(), claimType, withPhoneMatch);

    /// <summary>
    /// A unique name with no digits: a hex id often holds ten digits in a row, which DEC-032 refuses as a phone number
    /// in a public field.
    /// </summary>
    private static string LettersOnly(Guid id) =>
        new(id.ToString("N").Select(hex => (char)('a' + Convert.ToInt32(hex.ToString(), 16))).ToArray());

    /// <summary>A claim on a listing the claimant made and that is now published, without a phone match.</summary>
    public async Task<SubmittedClaim> SubmittedOwnPublishedClaimAsync()
    {
        var claimant = await SignInAsync();
        var businessId = await host.CreateDraftAsync(claimant.Token, $"Own Shop {LettersOnly(Guid.NewGuid())}");
        return await SubmitAsync(claimant, businessId, "NEW_BUSINESS_VERIFICATION", beforeSubmit: () => ExecuteAsync(
            """
            UPDATE provider.businesses SET publication_status = 'PUBLISHED', duplicate_acknowledged_at = NULL
            WHERE id = @id::uuid
            """,
            new { id = businessId }));
    }

    /// <summary>The claimant's own draft, named like an existing listing: its creator dismissed a duplicate.</summary>
    public async Task<SubmittedClaim> SubmittedDraftClaimAsync(string name = "Closed Plumbing")
    {
        var claimant = await SignInAsync();
        var businessId = await host.CreateDraftAsync(claimant.Token, name);
        return await SubmitAsync(claimant, businessId, "NEW_BUSINESS_VERIFICATION");
    }

    public async Task<JsonElement> JsonAsync(string token, string path)
    {
        var response = await host.SendAsync(HttpMethod.Get, path, token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ProviderApiTestHost.JsonAsync(response);
    }

    public static JsonElement ItemOf(JsonElement page, Guid caseId) =>
        Assert.Single(page.GetProperty("items").EnumerateArray(),
            item => item.GetProperty("caseId").GetGuid() == caseId);

    /// <summary>The STANDARD queue's due-soon and unassigned counts, zero when the queue has no open case.</summary>
    public static (int DueSoon, int Unassigned) StandardCounts(JsonElement summary)
    {
        foreach (var queue in summary.GetProperty("queues").EnumerateArray())
            if (queue.GetProperty("queue").GetString() == "STANDARD")
                return (queue.GetProperty("dueSoon").GetInt32(), queue.GetProperty("unassigned").GetInt32());
        return (0, 0);
    }

    public Task SetDueAsync(Guid caseId, DateTimeOffset dueAt) => ExecuteAsync(
        "UPDATE provider.verification_cases SET sla_due_at = @dueAt WHERE id = @caseId",
        new { caseId, dueAt = dueAt.UtcDateTime });

    /// <summary>The case's status, and a rejection on its claim, as a decision would leave them.</summary>
    public Task SetCaseStatusAsync(Guid caseId, string status) => ExecuteAsync("""
        UPDATE provider.verification_cases SET status = @status WHERE id = @caseId;
        UPDATE provider.claims SET decided_at = now(), decision_reason_code = 'INSUFFICIENT_EVIDENCE'
        WHERE id = (SELECT claim_id FROM provider.verification_cases WHERE id = @caseId);
        """, new { caseId, status });

    /// <summary>A reply to an info request and an appeal on the claim, as the claimant's endpoints add them.</summary>
    public Task AddResponseAndAppealAsync(SubmittedClaim claim) => ExecuteAsync("""
        INSERT INTO provider.claim_responses (id, claim_id, responder_user_id, note)
        VALUES (@responseId, @ClaimId, @ClaimantId, 'Here is the licence you asked for.');
        INSERT INTO provider.claim_appeals (id, claim_id, appellant_user_id, reason)
        VALUES (@appealId, @ClaimId, @ClaimantId, 'The shop has been ours since 2015, see the licence.');
        """, new
    {
        responseId = Guid.CreateVersion7(),
        appealId = Guid.CreateVersion7(),
        claim.ClaimId,
        claim.ClaimantId
    });

    /// <summary>Moves the claimant's account and draft back in time, so they are no longer new.</summary>
    public Task AgeAsync(SubmittedClaim claim, TimeSpan age) => ExecuteAsync("""
        UPDATE identity.users SET created_at = created_at - @age WHERE id = @ClaimantId;
        UPDATE provider.businesses SET created_at = created_at - @age
        WHERE id = (SELECT business_id FROM provider.claims WHERE id = @ClaimId);
        """, new { age, claim.ClaimantId, claim.ClaimId });

    /// <summary>A business-phone OTP match on the claim (PROV-02.2), as evidence with no file.</summary>
    public Task AddPhoneMatchAsync(Guid claimId) => ExecuteAsync("""
        INSERT INTO provider.claim_evidence (id, claim_id, evidence_type)
        VALUES (@id, @claimId, 'BUSINESS_PHONE_OTP')
        """, new { id = Guid.CreateVersion7(), claimId });

    public Task GrantBusinessRoleAsync(Guid userId, Guid businessId) => ExecuteAsync("""
        INSERT INTO identity.role_assignments (id, user_id, role, business_id, granted_reason)
        VALUES (@id, @userId, 'OWNER', @businessId, 'TEST')
        """, new { id = Guid.CreateVersion7(), userId, businessId });

    /// <summary>A past REJECTED claim of the claimant's, on another listing.</summary>
    public Task RejectEarlierClaimOfAsync(Guid claimantId) => ExecuteAsync("""
        INSERT INTO provider.claims (id, business_id, claimant_user_id, claim_type, relationship, status)
        VALUES (@id, @business::uuid, @claimantId, 'RECLAIM_UNMANAGED', 'OWNER', 'REJECTED')
        """, new { id = Guid.CreateVersion7(), business = ProfileSeed.MainBusiness, claimantId });

    /// <summary>API-90.4, If-Match the claim's current version unless <paramref name="version"/> is given.</summary>
    public async Task<HttpResponseMessage> DecideAsync(string token, SubmittedClaim claim, object decision,
        int? version = null)
    {
        var headers = new Dictionary<string, string>
        {
            ["Idempotency-Key"] = Guid.NewGuid().ToString(),
            ["If-Match"] = $"\"{version ?? await ClaimVersionAsync(claim.ClaimId)}\""
        };
        return await host.SendAsync(HttpMethod.Post, DecisionPath(claim.CaseId), token,
            decision, headers);
    }

    /// <summary>API-90.4a or API-90.4b (<paramref name="action"/> "escalate" or "link"), like a decision.</summary>
    public async Task<HttpResponseMessage> CaseActionAsync(string token, SubmittedClaim claim, string action,
        object body, int? version = null)
    {
        var headers = new Dictionary<string, string>
        {
            ["Idempotency-Key"] = Guid.NewGuid().ToString(),
            ["If-Match"] = $"\"{version ?? await ClaimVersionAsync(claim.ClaimId)}\""
        };
        return await host.SendAsync(HttpMethod.Post, $"/v1/admin/verification/{claim.CaseId}/{action}", token, body,
            headers);
    }

    public async Task<int> ClaimVersionAsync(Guid claimId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>(
            "SELECT version FROM provider.claims WHERE id = @claimId", new { claimId });
    }

    public async Task<T> ScalarAsync<T>(string sql, object parameters)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return (await connection.ExecuteScalarAsync<T>(sql, parameters))!;
    }

    public async Task<string> ClaimStatusAsync(Guid claimId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<string>(
            "SELECT status FROM provider.claims WHERE id = @claimId", new { claimId }) ?? "";
    }

    public async Task<(Guid? ActorId, string Diff)> AuditAsync(string action, Guid targetId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.QuerySingleAsync<(Guid?, string)>("""
            SELECT actor_id, diff::text FROM admin.audit_events
            WHERE action = @action AND target_id = @targetId
            ORDER BY occurred_at DESC, id DESC LIMIT 1
            """, new { action, targetId });
    }

    /// <summary>
    /// DEC-099 (ST-116): the action's audit row names the case's note by id and holds none of its words, which would
    /// stay there for 3 years.
    /// </summary>
    public async Task AssertAuditNamesItsNoteAsync(string action, SubmittedClaim claim, string note)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var (noteInCase, reasonText) = await connection.QuerySingleAsync<(string?, string?)>("""
            SELECT staffs.note, audit.reason_text FROM admin.audit_events audit
            LEFT JOIN provider.verification_case_notes staffs
              ON staffs.id = (audit.diff->>'noteId')::uuid AND staffs.case_id = @CaseId
            WHERE audit.action = @action AND audit.target_id = @ClaimId
            """, new { action, claim.ClaimId, claim.CaseId });
        Assert.Equal((note, null), (noteInCase, reasonText));
    }

    public async Task<int> AuditCountAsync(string action, Guid targetId)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        return await connection.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM admin.audit_events WHERE action = @action AND target_id = @targetId",
            new { action, targetId });
    }

    private async Task<SubmittedClaim> SubmitAsync((string Token, Guid UserId, string Phone) claimant,
        string businessId, string claimType, bool withPhoneMatch = false, Func<Task>? beforeSubmit = null)
    {
        var created = await host.ClaimAsync(claimant.Token, businessId, claimType);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var claimId = (await ProviderApiTestHost.JsonAsync(created)).GetProperty("id").GetGuid();
        var evidenceIds = new List<Guid>
        {
            await AttachAsync(claimant.Token, claimId, "GST_CERTIFICATE", "application/pdf", Gstin),
            await AttachAsync(claimant.Token, claimId, "STOREFRONT_PHOTO", "image/png", null)
        };
        if (withPhoneMatch) await AddPhoneMatchAsync(claimId);
        if (beforeSubmit is not null) await beforeSubmit();
        var submitted = await host.PostAsync($"/v1/provider/claims/{claimId}/submit", claimant.Token);
        Assert.Equal(HttpStatusCode.OK, submitted.StatusCode);
        await using var connection = await database.DataSource.OpenConnectionAsync();
        var caseId = await connection.ExecuteScalarAsync<Guid>(
            "SELECT id FROM provider.verification_cases WHERE claim_id = @claimId", new { claimId });
        return new SubmittedClaim(claimId, caseId, claimant.UserId, claimant.Token, claimant.Phone, evidenceIds);
    }

    private async Task<Guid> AttachAsync(string token, Guid claimId, string evidenceType, string mimeType,
        string? reference)
    {
        var mediaId = await EvidenceFiles.UploadAsync(host, database, token, mimeType);
        var response = await host.SendAsync(HttpMethod.Post, $"/v1/provider/claims/{claimId}/evidence", token,
            new { evidenceType, mediaAssetId = mediaId, reference });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ProviderApiTestHost.JsonAsync(response)).GetProperty("id").GetGuid();
    }

    private async Task<(string Token, Guid UserId, string Phone)> SignInAsync()
    {
        var phone = AuthTestHost.NewPhone();
        var signedIn = await host.Auth.SignInWithConsentsAsync(phone);
        return (AuthTestHost.AccessTokenOf(signedIn), StaffFactorSteps.UserIdOf(signedIn), phone);
    }

    private Task GrantStaffRoleAsync(Guid userId) => ExecuteAsync(
        "INSERT INTO identity.role_assignments (id, user_id, role) VALUES (@id, @userId, 'MODERATOR')",
        new { id = Guid.CreateVersion7(), userId });

    public async Task ExecuteAsync(string sql, object parameters)
    {
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync(sql, parameters);
    }
}
