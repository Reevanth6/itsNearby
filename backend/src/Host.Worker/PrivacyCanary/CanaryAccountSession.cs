using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Dapper;
using ItsNearby.Infrastructure;
using ItsNearby.Infrastructure.Telemetry;
using Npgsql;

namespace ItsNearby.Worker.PrivacyCanary;

/// <summary>
/// The seeded canary account's session (design §11, §13): each run refreshes it through the public
/// <c>/v1/auth/token/refresh</c>, as the app does, and keeps the rotated refresh token encrypted in
/// <c>platform.privacy_canary_session</c> (migration 0054). The configured token is only the first of the chain; a new
/// one in configuration starts it again. A refused refresh (the token was reused or expired) breaks the chain: the row
/// keeps no token and the signed-in check reports an error each run until the account is seeded again (runbook).
/// Only the canary job calls this, and the job runner runs one canary job at a time across workers (the schedule's
/// dedup key), so the row needs no lock.
/// </summary>
public sealed class CanaryAccountSession(NpgsqlDataSource dataSource, FieldEncryptor encryptor,
    CanaryProbeOptions probe)
{
    public const string RefreshPath = "v1/auth/token/refresh";

    /// <summary>Binds the ciphertext to its row and column (DB-00.9).</summary>
    private const string AssociatedData = "platform.privacy_canary_session.refresh_token_enc:1";

    private readonly byte[] _seedDigest = SHA256.HashData(Encoding.UTF8.GetBytes(probe.AccountRefreshToken!));

    /// <summary>A fresh access token, or null when the chain is broken or the refresh got no usable answer.</summary>
    public async Task<string?> AccessTokenAsync(HttpClient client, CancellationToken ct)
    {
        await using var connection = await dataSource.OpenConnectionAsync(ct);
        var stored = await connection.QuerySingleOrDefaultAsync<StoredSession>(new CommandDefinition(
            "SELECT seed_sha256 AS SeedDigest, refresh_token_enc AS Token, key_version AS KeyVersion " +
            "FROM platform.privacy_canary_session WHERE id = 1", cancellationToken: ct));
        if (RefreshTokenOf(stored) is not { } refreshToken) return null;

        using var response = await client.PostAsJsonAsync(RefreshPath, new { refreshToken }, ct);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            await SaveAsync(connection, rotated: null, ct);
            return null;
        }
        if (!response.IsSuccessStatusCode) return null;
        var signedIn = await response.Content.ReadFromJsonAsync<RefreshAnswer>(ct);
        if (signedIn?.AccessToken is not { } accessToken || signedIn.RefreshToken is not { } rotated) return null;
        await SaveAsync(connection, rotated, ct);
        return accessToken;
    }

    /// <summary>The stored token while the stored chain started from the configured seed, else the seed.</summary>
    private string? RefreshTokenOf(StoredSession? stored)
    {
        if (stored is null || !CryptographicOperations.FixedTimeEquals(stored.SeedDigest, _seedDigest))
            return probe.AccountRefreshToken;
        return stored.Token is null
            ? null
            : encryptor.Decrypt(new EncryptedValue(stored.Token, stored.KeyVersion!.Value), AssociatedData);
    }

    private async Task SaveAsync(NpgsqlConnection connection, string? rotated, CancellationToken ct)
    {
        var encrypted = rotated is null ? null : encryptor.Encrypt(rotated, AssociatedData);
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO platform.privacy_canary_session (id, seed_sha256, refresh_token_enc, key_version) " +
            "VALUES (1, @seed, @token, @keyVersion) " +
            "ON CONFLICT (id) DO UPDATE SET seed_sha256 = EXCLUDED.seed_sha256, " +
            "refresh_token_enc = EXCLUDED.refresh_token_enc, key_version = EXCLUDED.key_version",
            new { seed = _seedDigest, token = encrypted?.Ciphertext, keyVersion = encrypted?.KeyVersion },
            cancellationToken: ct));
    }

    private sealed record StoredSession(byte[] SeedDigest, byte[]? Token, short? KeyVersion);

    private sealed record RefreshAnswer(string? AccessToken, string? RefreshToken);
}
