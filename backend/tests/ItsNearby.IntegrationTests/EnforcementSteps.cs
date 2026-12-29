using Dapper;
using ItsNearby.Modules.Identity;

namespace ItsNearby.IntegrationTests;

/// <summary>ST-081 slice 2: what the tests of suspending and locking share (API-90.14, API-90.15).</summary>
internal sealed class EnforcementSteps(ProviderApiTestHost host, PostgresFixture database)
{
    public const string Note = "Two callers say it takes money and never delivers.";

    /// <summary>A PLATFORM_ADMIN whose one session has a verified staff factor.</summary>
    public Task<StaffMember> AdminAsync() => new VerificationSteps(host, database).AdminAsync();

    /// <summary>A grant as API-90.25 leaves it (StaffFactorStepUpTests), on the admin's one session.</summary>
    public async Task<string> GrantAsync(StaffMember admin)
    {
        var token = SecretHasher.NewOpaqueToken();
        await using var connection = await database.DataSource.OpenConnectionAsync();
        await connection.ExecuteAsync("""
            INSERT INTO identity.step_up_grants (id, session_id, purpose, expires_at, token_hash)
            SELECT @id, id, 'STAFF_ENFORCEMENT', @expiresAt, @hash FROM identity.sessions WHERE user_id = @UserId
            """, new
        {
            id = Guid.CreateVersion7(), expiresAt = host.Auth.Clock.UtcNow.AddMinutes(5),
            hash = SecretHasher.HashToken(token), admin.UserId
        });
        return token;
    }

    /// <summary>A change with a grant of its own: <c>/v1/admin/{kind}/{id}/{action}</c>.</summary>
    public async Task<HttpResponseMessage> ChangeAsync(StaffMember admin, string kind, Guid id, string action,
        string reasonCode, int? version = null, string[]? proofs = null) =>
        await SendAsync(admin, $"{kind}/{id}/{action}", reasonCode, await GrantAsync(admin), version, proofs: proofs);

    /// <summary>A change with the grant given, or none.</summary>
    public Task<HttpResponseMessage> SendAsync(StaffMember admin, string change, string reasonCode, string? grant,
        int? version = null, string? key = null, string[]? proofs = null)
    {
        var headers = new Dictionary<string, string> { ["Idempotency-Key"] = key ?? Guid.NewGuid().ToString() };
        if (grant is not null) headers["X-Step-Up-Token"] = grant;
        if (version is not null) headers["If-Match"] = $"\"{version}\"";
        return host.SendAsync(HttpMethod.Post, $"/v1/admin/{change}", admin.Token,
            new { reasonCode, note = Note, proofs }, headers);
    }
}
